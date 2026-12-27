# Phase 5: the campaign and its battles joined

Status (2026-12-23): **all 25 tasks are built** on the branch `phase-5`. They went into `main` on 2026-12-23 (pushed the same day) with the user's approval, together with convoy escorts and tankers for liquids. Factory levels, the escorts of company convoys and everything in `PLAYTEST_FIXES.md` went into `main` on 2026-12-26, after the user had played it. The issues they found come as a list of their own.

**Finish line** (from [DESIGN.md](DESIGN.md), section 12): a short campaign can be played with real-time operations that affect the map.

**Already built, don't do again:** playing attacks, defenses and raids from the campaign, with goals, time limits, retreat and saving. The table of what exists and
where is in [PHASE4.md](PHASE4.md), section F4.

## Milestones at a glance

| Milestone | Tasks | Models | What you have at the end |
|---|---|---|---|
| **A. The campaign counts in the battle** | A1 to A4 | 2 Sonnet, 2 Opus | Your research, your supply lines and the region's industry are there when you fight |
| **B. The battle counts in the campaign** | B1 to B3 | 2 Sonnet, 1 Opus | What you use, wreck and build in a battle is used, wrecked and built on the map |
| **C. Better battles** | C1 to C4 | 3 Sonnet, 1 Opus | An enemy that knows what it is there for, enemy raids to fight, regions that differ, custom battles |
| **D. Money and goods** | D1 to D4 | 3 Sonnet, 1 Opus | Crews cost money, money buys battle supplies, local nations buy, and the economy is measured again |
| **E. Electronic warfare** | E1 to E3 | 2 Sonnet, 1 Opus | Jammers, signals detection and silent mode, for both sides |
| **F. First energy technology** | F1 to F4 | 2 Sonnet, 1 Haiku, 1 Opus | Hybrid and electric vehicles, charging and solar, reached by research |
| **S and G. Small things and closing** | S1, G1, G2 | 1 Sonnet, 1 Opus, 1 Haiku | Known gaps closed; played and computed battles agree; docs current |

25 tasks: 15 Sonnet, 8 Opus, 2 Haiku. The milestones overlap in time; the [waves](#waves) say what runs when.

---

# What is left, checked against the code

Checked on 2026-12-22 at `7512153`. The earlier list in PHASE4.md was written before the logistics and repair plan.

| Item | What the code does today | Task |
|---|---|---|
| Technology | One `ResolvedStats` for the whole battle; `BattleSetup()` never fills `Tech`. The campaign itself does obey `unlocks` (`CampaignSim.Unlocked`), battles don't, and no technology uses it | A2 |
| Supply | `Economy.Strength` is fixed at 1, so every campaign battle gets the ordinary rolled supply, the same for both sides. Goods the headquarters starts with (450 steel and more) cost the campaign nothing | A3 |
| What stands in the region | Nothing of it is on the map. `Fortification` only multiplies the defender's starting goods | A4 |
| Goods used | The attacker's use is guessed from the battle's length, the defender's is zero. `LeftoverGoods` isn't read, and covers only the player | B1 |
| Raids and captures | Set damage from `rules.json`, whatever was destroyed. The player's lost buildings are listed, the enemy's aren't | B2 |
| Buildings that stay | `BattleResult` has the player's new buildings with their places, but no road cells, and the campaign saves none of it | B3 |
| The enemy commander | Nothing in `Ai/` reads the battle's goal or time limit | C1 |
| Enemy raids | `IsPlayed` leaves them out, and a raid's goal only counts the **enemy's** buildings, so the player can't be the one raided | C2 |
| Terrain | The theater uses six types (plains, coast, forest, hills, urban, industrial). The generator refuses all but `industrial_mixed`; only hills and water differ | C3 |
| Custom battles | Not begun | C4 |
| Crew pay, battle supplies, local buyers | Built | D1 to D3 |
| Electronic warfare, energy | Not begun. `drive.type` is declared in `units.json`, but only fuel is simulated | E, F |
| Vehicles sent in the turn of an attack | Still bring no fuel or ammunition for it | S1 |

**Corrected from the old list**

- "The save versions weren't raised" is only half true now: the battle's was raised to 25 by the logistics plan, the campaign's is still 4.
- Repairs, the Vehicle Repair Depot, two-way convoys and the Field Maintenance Vehicle exist, so campaign battles already have them.

**Added: missing for the finish line or found while checking**

1. **Hard is counted twice.** In campaign battles on Hard the enemy's starting goods and supply get 25% more, on top of the 10% its home makes. Question 7.
2. **No short campaign.** Wars are tuned to last 25 to 60 turns, which with battles of 30 to 90 minutes is far from short. Question 8.
3. **Played and computed battles will drift apart.** Computed ones know nothing of industry on the map, bunkers or bought supplies, so G1 compares the two again.
4. **The headless suite takes 27 to 29 seconds**, over the 20 that CLAUDE.md allows. S1 looks for the cause before more tests are added.
5. **`InputTest.cs` is one class in one file** that every interface task would edit. The setup step splits it.
6. **The technology tree already promises energy technology.** Hybrid drives, electric drive, tactical solar and battery storage exist, but only save fuel. F3 gives them the vehicles and buildings of their names instead of adding a second set.

## Boundary with Phase 6

Phase 6 has its own plan, `PHASE6.md`, written at the same time on a branch of its own. It starts when Phase 5 is complete. Its session agreed to this split on 2026-12-22. Terrain types were in both phases' lists; the user chose this split (question 9).

| Phase 5 | Phase 6 |
|---|---|
| One shared technology tree | Separate rosters, trees and faction differences |
| Jammer, signals detection, silent mode | GPS spoofing (nothing precision-guided exists yet), relays, drone ground stations, cyber |
| Hybrid and electric variants, charging station, battery carrier, solar | Battery swapping, reactors, captured power plants, lasers |
| Settings of the generator for the six terrain types in use (question 9) | How they look (ground, trees, buildings), new types, amphibious and airborne maps |

**What Phase 6 asked for, and where it is met:** each side's technology and what it may build (A2); any number and kind of entry points, not tied to a headquarters (A1, A3); facilities, saved buildings and
solar fields by type, owner and health, so that new types fit (A1, A4, B3); goods counted for any good (B1); goals that don't assume a headquarters on both sides (C1); custom battles that read vehicles, technology and terrain from the data (C4);
jamming and silence as rules for any unit (E1); charge as a second supply and power sources as data (F1, F2); the comparison of played and computed battles written down and repeatable (G1).

---

# Models

List prices looked up on 2026-12-22 ([source](https://platform.claude.com/docs/en/about-claude/pricing)); the figures in the older plans still hold.

| Model | Per million tokens, in / out | Reading from the cache | Used here for |
|---|---|---|---|
| Haiku 5.5 | $0.10 / $0.50; five times that for prompts over 100,000 tokens | $0.01 | Data in an existing format, closing docs |
| Sonnet 5.6 | $2 / $10 | $0.10 | Features whose rules are settled in the task |
| Opus 5.6 | $4 / $20 | $0.20 | Work where the right answer has to be found |
| Fable 5.2 | $8 / $40 | $0.20 | Not planned. Only if Opus is stuck after the rounds a task allows |

**What the earlier plans record**

- **Haiku** did the campaign's technologies, events and market (4D), a rename and the production figures. Its work held as long as format and tests existed. It stopped where told to:
  a failing test in H2 turned out to be an older fault in the rules.
- **Sonnet** built the campaign's economy, its whole interface and all eight logistics features from settled rules. No task there is recorded as moved up to Opus.
- **Opus** did the strategic AI, the convoy format, vehicles that decide for themselves, and balance. In the logistics plan it found three faults in where the opponent builds, which no test had shown.
- **Tuning is where time goes.** Four rounds on the assaults and three on the campaign ended with checks still open. Every balance task here stops after three rounds.

This is a judgment, not a measurement. A task that fails its tests after three attempts goes to the next model up, for that task only.

---

# Order

## Dependencies

"Needs" is a result the task can't do without. "After" is only about files that both edit.

| Task | Model, effort | Needs | After | Wave |
|---|---|---|---|---|
| [A1](#a1-groundwork) Groundwork | Sonnet, high | | | 1 |
| [D2](#d2-crew-pay) Crew pay | Sonnet, medium | | | 1 |
| [S1](#s1-small-things) Small things | Sonnet, medium | | | 1 |
| [A2](#a2-technology-for-each-side) Technology for each side | Sonnet, high | A1 | | 2 |
| [C2](#c2-enemy-raids-can-be-played) Enemy raids can be played | Sonnet, medium | A1 | | 2 |
| [C3](#c3-regions-that-differ) Regions that differ | Sonnet, medium | A1 | D2 | 2 |
| [A3](#a3-supply-from-the-campaign) Supply from the campaign | **Opus, high** | A1 | C2, C3 | 3 |
| [A4](#a4-what-stands-in-the-region) What stands in the region | **Opus, high** | A1, C3 | | 3 |
| [C1](#c1-a-commander-that-knows-the-goal) A commander that knows the goal | **Opus, high** | A1, C2 | A2 | 3 |
| [B1](#b1-goods-used-and-left) Goods used and left | Sonnet, medium | A3 | | 4 |
| [B2](#b2-raids-and-captures) Raids and captures | Sonnet, high | A4, C2 | | 4 |
| [B3](#b3-buildings-that-stay) Buildings that stay | **Opus, high** | A4 | | 4 |
| [D1](#d1-local-nations-buy) Local nations buy | Sonnet, medium | | D2 | 5 |
| [D3](#d3-money-for-battle-supplies) Money for battle supplies | Sonnet, high | A3, B1 | B3 | 5 |
| [E1](#e1-jamming-and-detection) Jamming and detection | Sonnet, high | A2 | | 5 |
| [D4](#d4-balance-of-the-campaign) Balance of the campaign | **Opus, high** | D1 to D3, B1 | | 6 |
| [E2](#e2-electronic-warfare-on-screen) Electronic warfare on screen | Sonnet, medium | E1 | | 6 |
| [F1](#f1-hybrid-and-electric-drives) Hybrid and electric drives | Sonnet, high | A2 | E1 | 6 |
| [E3](#e3-the-opponent-uses-electronic-warfare) The opponent uses electronic warfare | **Opus, high** | E1, C1 | | 7 |
| [F2](#f2-solar-and-charging-on-screen) Solar, and charging on screen | Sonnet, high | F1 | E2, D4 | 7 |
| [C4](#c4-custom-battles) Custom battles and a short war | Sonnet, medium | A2 to A4, C1, C3 | D4, F2 | 8 |
| [F3](#f3-the-technologies) The technologies | Haiku, medium | E1, F1, F2 | | 8 |
| [F4](#f4-the-opponent-goes-electric) The opponent goes electric | **Opus, high** | F3 | E3 | 9 |
| [G1](#g1-played-battles-against-computed-ones) Played battles against computed ones | **Opus, high** | everything above | | 10 |
| [G2](#g2-closing-the-docs) Closing the docs | Haiku, medium | G1 | | 11 |

```
A1 ─┬─ A2 ─┬─ E1 ─┬─ E2
    │      │      └─ E3 (also C1)
    │      └─ F1 ─── F2 ─── F3 ─── F4 ─── G1 ─── G2
    ├─ C2 ─── C1
    ├─ C3 ─── A4 ─┬─ B2 (also C2)
    │             └─ B3
    └─ A3 ─── B1 ─── D3 ─── D4 (also D1, D2)
S1, D1, D2: on their own          C4: A2, A3, A4, C1, C3
```

**Critical path:** A1 → A2 → F1 → F2 → F3 → F4 → G1 → G2, eight tasks. It takes eleven waves because three sessions at once is the limit (below) and because milestones A to D
come first on purpose: they are what the finish line asks for. Cutting electronic warfare doesn't shorten it; cutting energy does.

## Waves

| Wave | Tasks | After it |
|---|---|---|
| 0 | Setup, by the orchestrator | |
| 1 | A1, D2, S1 | |
| 2 | A2, C2, C3 | **Playtest 1.** Fight with your own technologies, on ground that differs by region, and defend against an enemy raid; crews cost money |
| 3 | A3, A4, C1 | |
| 4 | B1, B2, B3 | **Playtest 2.** The heart of the phase: raid a region's industry, take it, build there, and find it all again next time |
| 5 | D1, D3, E1 | |
| 6 | D4, E2, F1 | |
| 7 | E3, F2 | **Playtest 3.** Electronic warfare against an enemy that uses it, and buying supplies for a battle |
| 8 | C4, F3 | |
| 9 | F4 | |
| 10 | G1 | **Playtest 4.** A short war from start to finish |
| 11 | G2 | |

**Why this order.** Milestones A and B come first because the rest rests on their formats, but three things you can see (technology, raids, terrain) are pulled forward so that there is something
new after two waves. Terrain comes before what stands on it and before saved buildings, because both depend on a map that no longer changes.

## Shared files

Two tasks of one wave never edit the same file. These are the ones that would clash, and who has them:

| File | How it is handled |
|---|---|
| `CampaignSim.Battle.cs` | A1 splits it: `Battle.Setup.cs`, `.Tech.cs`, `.Supply.cs`, `.Ground.cs`, `.Goods.cs`, `.Damage.cs`, `.Structures.cs`. Each later task has its own part |
| `BattleSetup.cs`, `BattleResult.cs` | A1 adds every field that A, B and C need, with defaults that mean "as before", and fills those of the result. After it only C2 touches them |
| `BattleSim.cs` (`New`, `RollSupply`) | A1 moves them to `BattleSim.Start.cs` (A4, then B3) and `BattleSim.HomeSupply.cs` (A3, then D3) |
| `MapGenerator.cs` | C3 in wave 2, A4 in wave 3, nobody after |
| `campaign/rules.json`, `CampaignRules*.cs` | One task a wave: D2, C3, A3, B2, D3, D4, F2, C4 |
| `CampaignState.cs` | D2, B3, D3, then C4 |
| `Defs.cs`, `units.json`, `rules.json` | E1, F1, then F2 |
| `buildings.json` | A4, F1, then F2 |
| `campaign/descriptions.json` | Regions, facilities and orders only: D3 if it adds an order, then F2 |
| `Ai/*`, `ai.json` | A2, C1, E3, F4 |
| `StrategicAi.Economy.cs` | D2, D1, D4, F2, F4 |
| `StrategicAi.Army.cs` | D3, D4, F4 |
| `CampaignScreen.Turn.cs` / `.Military.cs` | C2, A3 / D3, F2 |
| `Main.cs`, `Hud.cs`, `PlayerInput.cs` | A2 (only reading stats), E2, F2, C4 |
| `Hud.Goal.cs`, `Hud.Result.cs` | C2, S1 |
| `Tests.cs`, `CampaignTests.cs`, `AiTests.cs`, `InputTest*.cs` | `InputTest` has one file for each section since wave 0. New tests go in a file of the task's own (`Tests.A3.cs`, `InputTest.A3.cs`); both classes are partial. A test that a new rule makes wrong is changed where it stands, and named in the report |
| Design docs | A task changes only the sections it names. If two still meet, the orchestrator settles it in the merge |
| `PHASE5.md` | Only the orchestrator |

**Saves.** A1 raises both versions. A4, E1, F1 and F2 add vehicles or buildings, which makes older saves unreadable by itself. So saves break at every merge
into `main`. Finish a campaign you care about before each. B3, D2 and D3 add fields with defaults.

---

# How it is run

- **One session and one worktree for each task,** started by the orchestrator with the task's model and effort. The brief is the task's text here and the rules below.
- **Integration branch:** `phase-5`, made from `main` at `4c937e0`, with "Rally points and fully supplied new vehicles" in it.
  Every task starts from the tip of `phase-5`.
- **The orchestrator** checks each result itself (reads the diff, runs the tests below), merges it into `phase-5`, ticks it here, adds an "As built" note with what later tasks must know, and starts the
  next wave. A task doesn't merge, and doesn't edit this file.
- **`main`** changes only when the user says so. Proposed: after each playtest.
- **Nothing waits between waves** (user, 2026-12-22): the orchestrator checks, merges and starts the next wave without asking. It stops only for a decision that is the user's, and before `main`.
  All playtesting waits until every change of the phase is in (user, 2026-12-23): playtests 1 to 4 become one, after G1 and before `main`. What it turns up is fixed then.
- **You play** from `phase-5`, in a worktree of its own that no task uses, so that your copy in `C:/Dev/logrts` stays as it is until you merge.

**At once:** at most **three** task sessions. The computer has 6 cores, and only one Godot test and one set of duels can run at a time. A task that needs either waits for the lock file in the shared notes
folder (`godot.lock`, `duel.lock`: the task's name and the time, deleted afterwards). C1, E3 and F4 use duels, so they are never in the same wave.

**After each merge**

| Always | When |
|---|---|
| The whole headless suite (about 30 s) | |
| The in-game sections the task touched | Interface or input changed |
| `campaigns --check` (about a minute) | A3, B1 to B3, D1 to D4, F2 to F4 |
| `campaigns --battles --seeds=1-12 --stop=500` | A2 to A4, B1 to B3, C1, C2, D3, F4 |
| `duel --check=3` (5 to 6 minutes) and the open duel checks in one line | A2, C1, E1, E3, F1, F4 |
| `bench` | A2, E1, F1 |
| **At the end of a wave:** all in-game sections (about 2 minutes), and one battle started, saved and loaded from a campaign | |

Open duel checks 4, 5 and 6 and the three campaign checks that miss are reported, never chased. The one exception is D4, whose job the campaign checks are.

**Wave 0, by the orchestrator:** make `phase-5`; make `InputTest` a partial class with one file for each section, nothing else changed; `run.ps1` finds Godot from a worktree (done; `nuget.config` has the same path but builds work, because the packages are cached); record the figures of `duel`, `campaigns --check` and `campaigns --battles` to compare with.

### What wave 0 found

Figures at `4c937e0`, to compare with. The full output is in the shared notes folder, `baseline`.

| Check | Figure |
|---|---|
| Headless suite | 307 of 307, 28 s. Most of it is a few tests over many maps |
| In-game sections | All pass, 123 s together |
| `bench`, average tick | 1.96 ms against the scripted enemy, 2.49 ms with equal sides; worst 14 and 20 ms |
| `duel --check=3` | 71 of 80 (needs 70): **almost no margin**, so a small change can miss it. Compare battle by battle |
| `campaigns --check` | Misses the three known ones: 299 of 300, 285 of 300, 339 of 350 |
| `campaigns --battles` | **Always with `--stop=500`.** Without it, battles still going after 50 real seconds are cut off, so the figures depend on how busy the PC is. |
| Open duel checks, from the rally points session | 4 at 6 of 8, 5 at 12 and 2 of 16, 6 at 2 and 3 of 16 |

What rally points changed, for tasks that touch vehicles: new vehicles get their supplies in `AddUnit`, and any new way of making them must call `SendToRally`. Put a vehicle in a company with `JoinCompany`, `AddToCompany`, `FormCompany` or `Reinforce`,
never through `Unit.Company`. A new order goes through `LeaveJob` or `LeaveDepot`. The user hasn't playtested it yet, so its distances may change.

After each wave the orchestrator records new figures beside `baseline`, in `wave1` and so on. A task compares with the newest.

## Rules for every task

1. Read [CLAUDE.md](CLAUDE.md), *Decided* and *Shared files* here, the task, and the files it names, before changing anything. Interface work: [UI_GUIDE.md](UI_GUIDE.md) and its checklist.
2. Do only this task. Note anything else in the report.
3. **Battles on their own must not change** (sandbox, skirmish, base against base), unless the task says so. Same seed, same duel figures.
4. Figures go in data files. Those here are starting points.
5. Every rule gets a headless test, every new control an in-game check. Never weaken a test. New headless tests take under a second together.
6. Both sides follow the same rules, and the commander acts only through orders (AI_OPPONENT.md, section 2).
7. Gray-box models and SVG icons only. No paid generation.
8. Commit on your own branch. Report what changed, what to look at, what wasn't checked, and what later tasks must know. The repository is public: nothing private in it.
9. **Stop and ask** when a test fails after three different attempts, the code isn't as described, or a decision gets in the way.

## Decided

By the user on 2026-12-22 and before. Don't reopen these in a task.

| Subject | Decision |
|---|---|
| Key regions | Held for 8 turns (built) |
| Time limits | 90, 45 and 30 minutes, until the user has fought more full battles |
| Crew pay | About 2 money a turn for each vehicle, in a force or waiting at home |
| Battle supplies | Money buys extra steel and parts that arrive during a battle |
| Local nations | Also buy a few goods each, at better than the world market's price; deliveries improve relations |
| Enemy raids | Can be played or left to the computer. Buildups stay worked out |
| Production, repair prices, the opponent's steel spending | Stay as they are |
| Vehicles built in a battle | Only replace losses; no side comes back with more than it sent (CAMPAIGN.md, section 10) |
| Maps | Terrain always the same; the player's buildings and roads saved exactly; everything else made again from the region's levels (CAMPAIGN.md, section 12) |
| Goods | The list stays at 12. Charge isn't a good (DESIGN.md, section 8.5) |
| 3D models | None generated until the user asks |

## Questions, answered

The user answered all nine on 2026-12-22, each as recommended. The tasks refer to them by number. Don't reopen them in a task.

| # | Question | Decision | Used by |
|---|---|---|---|
| 1 | What happens when a nation can't pay its crews? | It pays what it can. For the unpaid share, war support falls by up to 2 a turn, and vehicle plants stop until all are paid. Nobody deserts and no vehicle is lost | D2, wave 1 |
| 2 | How poor can a battle's supply get? | Links and stocks set the rate, but never under a third of today's, so that every battle can be played. The most is one and a half times today's | A3, wave 3 |
| 3 | What stands on the battle map, and does it work? | The holder's facilities, up to six buildings, as an industrial site with a forward operating base. They work and can be destroyed, not taken over (that is in no phase yet). Fortification gives the defender bunkers that shelter vehicles near them, without guns, since turrets aren't decided | A4, wave 3 |
| 4 | What becomes of your saved buildings when the enemy takes the region? | Buildings are lost, roads and bridges stay | B3, wave 4 |
| 5 | What do battle supplies cost? | Ordered with the operation: steel and parts, each up to half of today's normal rate, at 1.5 times the market price. You pay for what arrives. The computer may do the same. A full order for 90 minutes is about 6,000 money | D3, wave 5 |
| 6 | How much electronic warfare and energy belongs here? | As in *Boundary with Phase 6*: two vehicles and silent mode; hybrid and electric variants of the armed robot, recon vehicle and cargo truck (DESIGN.md: light vehicles first), a hybrid tank, a charging station, a battery carrier and solar | E1, wave 5 |
| 7 | Hard gives the enemy 25% more goods in battles, and its campaign home 10% more. Both? | Only the 10%, once supply comes from the campaign. Battles on their own keep the 25% | A3, wave 3 |
| 8 | Should there be a short war to choose at the start? | Yes: key regions held for 4 turns, and an armistice after 30. The normal war stays as it is | C4, wave 8 |
| 9 | Terrain types are listed for both phases. Where do they belong? | The shape of the land here (C3), its look in Phase 6. Changing the land after B3 would move the ground under saved bases | C3, wave 2 |

---

# A. The campaign counts in the battle

## A1 Groundwork

**Sonnet, high.** Moving code and settling formats that seven tasks rely on; no new rules, but many places to get right.

**Goal:** everything later tasks need to pass between the layers has a place, and nobody has to edit the same file for it.

**Read:** CAMPAIGN.md 8, 9 and 12; `CampaignSim.Battle.cs`, `CampaignSim.Operations.cs`, `BattleSetup.cs`, `BattleResult.cs`, `BattleSim.cs`.

**Build:**
1. The splits in *Shared files*. Nothing behaves differently.
2. `BattleSetup`: technologies for each side; supply lines for each side; structures with owner, type, exact place, health and a tag that says which facility they stand for; roads and bridges to restore; whether the player is the one raided.
3. `BattleResult`, filled in now: goods left and goods used for both sides (started with + arrived + produced − left); buildings of the setup destroyed or damaged, by tag, for both sides; road cells and bridges built, with places; which goods arrived at entry points.
4. Empty calls in `CampaignSim.Operations.cs` at the places where B2 and B3 come in, for played and computed fights, so that they needn't share the file.
5. Raise both save versions. Correct the comments in `AutoResolve.cs`, `OperationResult.cs` and `BattleResult.cs` that call campaign battles future work.

**Settled:** a new field left empty means "as before". The campaign doesn't read the new results yet.

**Tests:** `ASetupWithoutTheNewFieldsPlaysAsBefore`; `GoodsAreConservedInTheResult` (both sides); `DestroyedStructuresAreReportedByTag`; `BuiltRoadsAreReportedWithPlaces`; save and load.

**Done when** the duel and campaign figures equal those of wave 0. **Your check:** none.

**Touches:** the files in *Read*, `SaveGame.cs`, `CampaignSave.cs`, `AutoResolve.cs`, `OperationResult.cs`.

## A2 Technology for each side

**Sonnet, high.** Wide but mechanical: stats are read in some 55 files, and equal duel figures prove that nothing else changed.

**Goal:** what you researched works in your battles, and what the enemy researched works for them.

**Read:** DESIGN.md 3 (rule 3); `ResolvedStats` in `Defs.cs`; every use of `Stats.`; `CampaignSim.Research.cs`; `Battle.Tech.cs`.

**Build:**
1. One `ResolvedStats` for each owner. Units and buildings use their owner's; what the player sees of the enemy uses the enemy's.
2. Campaign battles fill in both nations' technologies, traits included.
3. `unlocks` hold in battles: what is locked can't be built, says which technology it needs, and is grayed in the build menu. The commander leaves it out of its plans without getting stuck on an opening step.

**Watch for:** code that asks for stats by type without knowing the owner; shared caches in movement and sight; `Strength` judging an enemy by its own technologies.

**Tests:** `EachSideHasItsOwnTechnology`; `ACampaignBattleBringsBothNationsTechnologies`; `ALockedUnitCantBeBuilt`; `TheCommanderSkipsWhatIsLocked`; both layers still count strength alike.

**Done when** duels without technologies give the same figures as before, and `bench` is no slower. **Your check:** research better armor, then compare a tank's panel in the next battle.

**Touches:** `Defs.cs`, `BattleSim.*`, `Ai/*`, readers of stats in `game/scripts` (but not `Hud.Goal.cs`, `TerrainView.cs` only for the reading), `Battle.Tech.cs`. UNITS.md 8.

## A3 Supply from the campaign

**Opus, high.** The two layers count differently, and the right scale has to be found: enough to matter, never so little that a battle is lost before it starts.

**Goal:** a well-connected region feeds a battle, a cut-off one starves it, and what a battle takes comes out of the campaign's stocks.

**Read:** DESIGN.md 8.4; CAMPAIGN.md 4.3 and 8; PHASE4.md, "The bridge between battle and campaign figures"; `CampaignSim.Network.cs`, `CampaignSim.Supply.cs`, `BattleSim.HomeSupply.cs`, `Battle.Supply.cs`.

**Build:**
1. For each side, rates by good from the room left on the links into its end of the battle and from the stock that can be reached. A turn is 60 minutes of battle. The attacker is fed through the region it starts from.
2. Road, rail and port decide the entry points: which exist, their kind, and how much each carries. A side always has at least one.
3. What the headquarters starts with comes out of the region's stock as far as there is any. The floor of question 2 fills the rest for free. The extra goods for ground and fortification go: A4 puts bunkers there instead.
4. The bonus of Hard, by question 7.
5. The battle's window shows both sides' supply ("Steel 22 a minute by rail") and the technologies that count in it. For the enemy only what `NationView` knows.
6. The forecast and the strategic AI count with the same figures.

**Watch for:** paying twice, here and in `BringToOperation`; goods that arrive but were never taken from a stock. B1 settles the account after the battle, so say exactly what was only reserved.

**Tests:** `BetterRoadsBringMoreSupply`; `ACutOffSideGetsOnlyTheFloor`; `SupplyComesOutOfTheStocks`; `EachSideHasAnEntryPoint`; `HardCountsItsBonusOnce`.

**Done when** in `campaigns --battles` no side stands still for want of supply above the floor, and the spread between a rich and a poor region is reported. **Your check:** attack once from a rail region and once from a poor one.

**Touches:** the files named, `campaign/rules.json`, `CampaignScreen.Turn.cs`.

## A4 What stands in the region

**Opus, high.** Map generation with three demands that pull apart: fair, always the same, and different by region.

**Goal:** Ironmoor has its mines and its steel mill, and a fortified region looks and fights like one.

**Read:** DESIGN.md 10; CAMPAIGN.md 8 and 12; `MapGenerator.cs`, `BattleSim.Start.cs`, `Battle.Ground.cs`, `BasePlanner.cs` (reading only).

**Build:**
1. The region's facilities as real buildings of its holder, as in question 3: which ones, where, how damaged. A facility of several levels is several buildings, the largest first, six at most.
2. Existing roads by the region's road level, a rail line where it has rail.
3. Bunkers by fortification level around the defender's base: sturdy, without guns, and the defender's vehicles close to one take less damage. (A3 takes out the extra starting goods that fortification gives today.)
4. The same map whatever the levels are. Structures are placed afterwards with random numbers of their own, so that a new road or a lost mill doesn't move a hill, a river or a deposit. B3 depends on this.

**Watch for:** the player is always side 1 and starts at the same end, whether attacking or defending; `Variation`, which picks another seed when a map is unfair; working industry for one side only, which is meant, but makes the attack harder.

**Tests:** `TheRegionsIndustryStandsOnTheMap`; `ChangingLevelsNeverMovesTheGround` (all 28 regions); `EveryRegionMakesAFairMap`; `DamagedFacilitiesStartDamaged`; `FortificationPutsUpBunkers`.

**Done when** all 28 regions generate on every level, and screenshots of six are shared. **Your check:** attack Ironmoor; can you tell what it is known for?

**Touches:** the files named except `BasePlanner.cs`; `BattleSim.Combat.cs`, `buildings.json` (the bunker, which can't be built), its gray box in `Models.cs`.

---

# B. The battle counts in the campaign

## B1 Goods used and left

**Sonnet, medium.** Bookkeeping from figures that A1 delivers.

**Read:** CAMPAIGN.md 9; `Battle.Goods.cs`; what A3 says is reserved.

**Build:** both sides pay for what they used, from the stock it came from; what is left goes back there, as far as the storage holds. Goods made in the battle from the region's deposits stay in the region if you hold it. The loser's leftovers
fall to the winner by the existing capture share. Auto-resolved fights stay as they are.

**Settled:** nothing is paid twice, and a stock never goes below zero. The rows of the turn report are B2's.

**Tests:** `TheDefenderPaysForWhatItUsed`; `LeftoversGoBackToTheStock`; `NothingIsPaidTwice`; `TheWinnerTakesPartOfWhatIsLeft`.

**Done when** the campaign's goods before a battle equal those after it plus what was used, in 12 played battles. **Your check:** the region's stock before and after a battle.

**Touches:** `Battle.Goods.cs` only, and its tests.

## B2 Raids and captures

**Sonnet, high.** The rules are settled, but damage has to be translated between buildings and levels in both directions.

**Read:** `Aftermath` in `CampaignSim.Operations.cs`; `Battle.Damage.cs`; A4's tags.

**Build:** in played battles, damage to the region is what was wrecked: a destroyed building is its share of the facility's levels, a damaged one in proportion. Wrecked bridges and entry roads count toward the transport damage.
A won raid that wrecks only forward operating bases burns part of the stock. Captured vehicles stay drawn by rule, from the enemy's real losses. The turn report names what was destroyed. The rules for computed fights stay.

**Tests:** `ARaidDamagesWhatItDestroyed`; `AnUntouchedMillWorksAfterTheCapture`; `RepairedInTheBattleIsRepairedAfter`; `DamageNeverPassesTheWhole`.

**Done when** the region's panel shows after a raid what you saw burn. **Your check:** raid a region with a refinery, destroy only that, and look at the region.

**Touches:** `Battle.Damage.cs`, `CampaignSim.Operations.cs`, `TurnReport.cs`, `CampaignScreen.Reports.cs`, `campaign/rules.json`.

## B3 Buildings that stay

**Opus, high.** Restoring a base exactly, on a map whose surroundings may have changed, with goods, roads and leveled ground.

**Read:** CAMPAIGN.md 12; `BattleSim.Start.cs`, `Battle.Structures.cs`, `MapState.Level`, `BattleSim.Bridges.cs`.

**Build:**
1. Each region saves the player's finished buildings with place and health, and roads and bridges.
2. The next battle there begins with them, on the same ground, connected to the base network. Supply lines aren't restored.
3. Where a saved building meets something A4 has put up, the saved one stays.
4. Lost regions by question 4. A battle left to the computer damages saved buildings by the same share as facilities.
5. The region's panel says what stands there.

**Watch for:** goods inside restored buildings (B1 has already counted them); a commander on the other side who should find these buildings by scouting, not know them; saves that grow with every battle.

**Tests:** `ABaseIsThereTheNextTime`; `DestroyedBuildingsDontComeBack`; `RoadsAndBridgesComeBack`; `ALostRegionKeepsItsRoads`; `RestoringTwiceChangesNothing`; a campaign with bases in ten regions saves and loads.

**Done when** the same base survives three battles in a row unchanged. **Your check:** build a base, win, and be attacked there.

**Touches:** `Battle.Structures.cs`, `BattleSim.Start.cs`, `CampaignState.cs`, `CampaignScreen.cs` (region panel).

---

# C. Better battles

## C1 A commander that knows the goal

**Opus, high.** Planning behavior, in the part of the game where most rounds have been spent.

**Goal:** the enemy attacks because it has 45 minutes, defends because it only has to hold, and raids what a raid is for.

**Read:** AI_OPPONENT.md 2, 9, 11, 12 and 16; `Strategist.cs`, `AssaultHandler.cs`, `RaidHandler.cs`, `DefendHandler.cs`, `Staging.cs`, `CampaignBattles.cs`.

**Build:**
1. `SideView` gives it the goal and the time left, which both sides know. Nothing else is new knowledge.
2. **Attacking:** it plans backward from the limit: when the last assault must leave, what it can build until then, and all in at the end. It starts with a real army, so it needn't build for 20 minutes first.
3. **Defending:** it holds, repairs, counterattacks when it is clearly stronger, and doesn't throw its army away.
4. **Raiding:** straight for the forward operating bases, no economy beyond its needs, home before it is destroyed.
5. Figures in `ai.json` by role. Without a goal it plays as today.

**Settled:** levels differ as in section 12. No tuning for the open duel checks.

**Tests:** `WithoutAGoalItPlaysAsBefore` (the same orders); `AnAttackerLeavesInTime`; `ADefenderKeepsItsArmyHome`; `ARaiderGoesForTheBases`.

**Done when** in 24 battles of each kind from `campaigns --battles` an attacker reaches the enemy's base in at least three quarters. Three rounds, then report the figures. **Your check:** one defense and one attack on Normal.

**Touches:** `Ai/*`, `ai.json`, `CampaignBattles.cs`. AI_OPPONENT.md.

## C2 Enemy raids can be played

**Sonnet, medium.** The mirror of what the player's raid already does.

**Read:** CAMPAIGN.md 10; `IsPlayed`, `Battle.Setup.cs`, `CheckOutcome` and `RaidTargetsLeft`, `Hud.Goal.cs`, `CampaignScreen.Turn.cs`.

**Build:** the turn also stops for an enemy raid on a region where the player has forces. The player has four forward operating bases and must keep two for 30 minutes; the enemy's raiders are the computed ones, and the part of the garrison that meets them too.
Losing the enemy's raiding force ends it early. Fight it or leave it to the computer, as with other battles. The goal bar shows the bases left.

**Tests:** `TheTurnStopsForAnEnemyRaid`; `LosingThreeBasesLosesTheRaid`; `AfterTheTimeTheDefenderHasHeld`; in-game: the window, the goal bar, both buttons.

**Done when** both ways through the window work, and saving in the middle does. **Your check:** the first enemy raid in a campaign. Until C1 the raiders play as in an even battle.

**Touches:** `CampaignSim.Battle.cs`, `Battle.Setup.cs`, `BattleSetup.cs`, `BattleResult.cs`, `Hud.Goal.cs`, `CampaignScreen.Turn.cs`.

## C3 Regions that differ

**Sonnet, medium.** Settings for a generator that exists, judged by screenshots.

**Read:** DESIGN.md 10; `MapGenerator.cs`; `Battle.Ground.cs`; STYLE_GUIDE.md on terrain.

**Build:** a set of figures for each of the six terrain types in the theater, in a data file: hills, water, woods, number and size of towns, fields. Forest closes in and has few towns; plains are open; urban is mostly streets; coast has the sea along one edge.
`industrial_mixed` stays exactly as it is. No new art and no new ground types.

**Settled:** every map stays fair and passable, by the tests that exist.

**Tests:** `IndustrialMapsAreUnchanged`; `EveryTerrainMakesAFairMap` (all 28 regions); `TerrainTypesDiffer` (share of woods, water and town by type).

**Done when** six screenshots, one of each type, can be told apart. **Your check:** those screenshots; you are the art director.

**Touches:** `MapGenerator.cs`, `Battle.Ground.cs`, `campaign/rules.json`, a new `terrain.json`. Not `TerrainView.cs`.

## C4 Custom battles

**Sonnet, medium.** A window over a setup that exists.

**Read:** DESIGN.md 4; `CampaignStart.cs`, `Main.cs`, `Battle.Setup.cs`.

**Build:**
1. "Custom battle" in the menu: region of the theater, operation and side, size of both armies, supply (poor, normal, rich), technology (none, tier 1, all), level. The result screen leads back to the menu.
2. It makes the setup through the campaign's own code, from a campaign state made for it, not through a second builder.
3. By question 8: the length of the war in the window that starts a campaign.

**Tests:** `ACustomBattleIsACampaignBattle` (the same setup from the same figures); `AShortWarEndsSooner`; in-game: start one, play, go back.

**Done when** each operation starts from both sides. **Your check:** the window, and one battle you couldn't otherwise reach quickly.

**Touches:** a new window file, `CampaignStart.cs`, `Main.cs`, `CampaignState.cs`, `CampaignSim.Control.cs`, `campaign/rules.json`.

**As built (2026-12-23).** A custom battle is a campaign state stopped at that battle (`CampaignSim.Custom.cs`), so its setup is the campaign's own. Supply is set directly (a third, the usual,
one and a half times), whatever the region's links. The Isle of Lirio can't be chosen: it has no land neighbor to attack from. In a raid only a part of each army comes. A short war holds the key
regions for 4 turns and ends after turn 30; read victory figures from `CampaignSim.Victory`, never `Data.Rules.Victory`. Campaign save version 6.

---

# D. Money and goods

## D1 Local nations buy

**Sonnet, medium.** The other direction of agreements that exist.

**Read:** CAMPAIGN.md 3; `CampaignSim.Trade.cs`, `nations.json`, `market.json`, `CampaignScreen.Economy.cs`.

**Build:** a `wants` list for each local nation: two or three goods it doesn't make, with an amount for a turn. It offers to buy them at 1.1 times the market price, against the half that the market pays. Goods go over the network, and deliveries improve relations.
The AI accepts such offers for what it has too much of. The trade window shows buying and selling apart.

**Tests:** `ALocalNationOffersToBuy`; `ADeliveryPaysAndWarmsRelations`; `NoRouteNoSale`; `TheAiSellsOnlyItsSurplus`.

**Done when** `campaigns --check` is reported. **Your check:** the trade window.

**Touches:** the files named, `CampaignOrders.Trade.cs`, `StrategicAi.Economy.cs`, `CampaignData.cs`. Leaves `CampaignState.cs` alone: `Agreement` already names a buyer and a seller.

## D2 Crew pay

**Sonnet, medium.** One rule, settled but for question 1.

**Read:** CAMPAIGN.md 3 and 4.3; PHASE4.md, "Open campaign checks"; `CampaignSim.Upkeep.cs`, `StrategicAi.Economy.cs`, `CampaignScreen.Bar.cs`.

**Build:** 2 money a turn for each vehicle of a major nation, in a force or in the pool, after trade. What happens unpaid, by question 1. The tooltip of the money shows income, pay and what is left next turn, and warns two turns ahead. The AI keeps enough for pay and
stops building before it can't.

**From the trial:** 2 a vehicle cut the money left at the end from about 58,000 to 35,500 a side, with slightly too many wars short of a good (82 of 96 supplied, needs 84). 3 or more was clearly worse.

**Tests:** `EveryVehicleCostsPay`; `UnpaidCrewsCostWarSupport`; `NoVehicleIsLostForWantOfPay`; `TheAiKeepsMoneyForItsCrews`.

**Done when** `campaigns --check` is reported against wave 0; D4 does the tuning. **Your check:** the money tooltip.

**Touches:** the files named, `campaign/rules.json`, `CampaignRules.cs`, `CampaignState.cs`, `TurnReport.cs`, `CampaignScreen.Reports.cs`.

## D3 Money for battle supplies

**Sonnet, high.** Settled by question 5, but it crosses both layers and both sides.

**Read:** A3's and B1's notes; `CampaignOrders.War.cs`, `Battle.Supply.cs`, `CampaignScreen.Military.cs`, `StrategicAi.Army.cs`.

**Build:** steel and parts to order with an operation, each up to the limit, with the price beside it; also in the window of a battle the enemy forces on you. They arrive at your entry points on top of the rest, evenly over the time limit. Paid by what arrived. A battle left to
the computer uses none and costs nothing. The AI orders some when money is plentiful and the forecast is close.

**Tests:** `BoughtSuppliesArriveInTheBattle`; `OnlyWhatArrivedIsPaid`; `TheLimitHolds`; `TheAiBuysOnlyWhatItCanAfford`; in-game: the two amounts.

**Done when** the account of B1 still balances with them. **Your check:** buy the most for an attack. Is it worth the money?

**Touches:** the files named, `BattleSim.HomeSupply.cs`, `CampaignState.cs`, `campaign/rules.json`, `CampaignScreen.Turn.cs`.

## D4 Balance of the campaign

**Opus, high.** Pay, purchases, sales and real battle use all pull on the same stocks.

**Read:** PHASE4.md, F2 and "Open campaign checks"; the notes of A3, B1 and D1 to D3.

**Do:** find out first why steel runs out (61 of 400 wars are short of a good for long), with figures. Then at most three rounds, data before rules before AI. Aim at the checks that miss: wars that end on time 299 (needs 300), hard beats easy 285 (300), no long shortage 339 (350).
Money should be worth having: neither piled up nor always gone. Also compare wars where one side plays its battles.

**Settled:** key regions, time limits, production speed, repair prices and pay of about 2 stay. A variant within chance isn't kept.

**Done when** the rounds are in a table here, and the user has decided about what still misses. **Your check:** the table.

**Touches:** `campaign/*.json` except `descriptions.json`, and `StrategicAi*.cs` if data isn't enough.

**As built (2026-12-23).** Three causes: the computer bought only the good it was worst short of (one war went 33 turns without steel with 160,000 money, because fuel was always worse);
the nation that ordered second found the best offers gone; and the west had two borders the east lacked. Now it buys all it lacks, the nations take turns at ordering first, and the two halves
of the map mirror each other. Of 400 even wars and 400 of hard against easy:

| Version | On time (300) | One nation wins (at most 275) | Hard beats easy (300) | No long shortage (350) | Nothing piled up (300) | Money left |
|---|---|---|---|---|---|---|
| Before | 314 | 206 | 277 | 329 | 389 | 48,270 |
| Buys all it lacks | 295 | 273 | 274 | 388 | 381 | 14,385 |
| and takes turns at going first | 295 | 290 | 278 | 390 | 371 | 14,195 |
| and counts only what has arrived (not kept) | 298 | 281 | 268 | 376 | 393 | 12,567 |
| **Takes turns, and the map mended (kept)** | **305** | **209** | **299** | **373** | **381** | **13,321** |
| and counts only what has arrived (not kept) | 319 | 219 | 295 | 362 | 384 | 12,188 |

Still missing, for the user to judge at the end: hard beats easy, by one war. `campaigns --played` fights the west's battles in real time: in 12 wars of up to 20 turns it won 236 of 338 battles (70%)
and 6 of the wars by turn 19; worked out, none of the 12 was over by turn 20. A side that plays its battles does clearly better, which is for G1 to weigh.
Tests: `TheTheaterIsFair`, `TheComputerBuysAllItLacks`, `TheNationsTakeTurnsAtGoingFirst`.

---

# E. Electronic warfare

## E1 Jamming and detection

**Sonnet, high.** The rules stand in UNITS.md 3; the control network they act on exists.

**Read:** UNITS.md 2 and 3; `BattleSim.Network.cs`, `BattleSim.Fog.cs`, `BattleSim.Drones.cs`; `units.json`.

**Build:**
1. **Jammer vehicle:** inside its circle (250 m) the enemy has no network coverage, and strike drones lose their link. It moves slowly while jamming.
2. **Signals-detection vehicle:** finds what transmits within 900 m, through woods, as a place without a type; two of them, or one that has moved on, show it exactly.
3. **What transmits:** jammers, mobile command posts, headquarters, and drone launchers while their drones fly. **Silent mode** for jammers and command posts: hidden from detection, and without effect.
4. Both can be made at a vehicle plant, belong in companies, use fuel and need a crew. Neither has a weapon. Until F3 no technology holds them back, so playtest 3 can use them in a campaign.

**Settled:** what losing the network does stays as it is. Crewed vehicles go on fighting.

**Watch for:** coverage is worked out every few ticks for all units, so run `bench`; the scripted enemies of the sandbox are always linked and stay so.

**Tests:** `AJammerCutsTheEnemysNetwork`; `ItLeavesItsOwnAlone`; `ATransmitterIsLocated`; `SilentIsHiddenAndUseless`; `JammedRobotsKeepTheirLastOrders`; save and load.

**Done when** the rules work headless and duels without the new vehicles are unchanged. **Your check:** none; E2 shows it.

**Touches:** a new `BattleSim.Signals.cs`, the files named, `Defs.cs`, `BattleState.cs`, `rules.json`, `Hud.Companies.cs`, `Models.cs` (gray boxes). UNITS.md, "In the game now".

## E2 Electronic warfare on screen

**Sonnet, medium.** Interface by the guide, on finished rules.

**Read:** UI_GUIDE.md; STYLE_GUIDE.md on effects; `NetworkOverlay.cs`, `Hud.Fight.cs`, `PlayerInput.cs`, `Minimap.cs`.

**Build:** icons for both vehicles; jammed ground in the network overlay, for the enemy's jammers only what you know; located transmitters on the map and minimap, with their uncertainty; a silent-mode button and key; a clear sign on units that are jammed; an alert when a company loses the network
to jamming; the voices' radio dropouts if they cost little.

**Tests:** in-game, `combat`: switch silent mode by key and button; the overlay follows a jammer; an alert appears once.

**Done when** the checklist in UI_GUIDE.md section 12 is met, with screenshots. **Your check:** can you tell at a glance why a robot doesn't obey?

**Touches:** the files named, `Alerts.cs`, `README.md` (keys).

## E3 The opponent uses electronic warfare

**Opus, high.** When to transmit is a decision, not a rule.

**Read:** AI_OPPONENT.md 2, 8, 9 and 16; E1's and C1's notes.

**Build:** it makes a few of both vehicles when it can afford them; a jammer goes with the assault and starts when the fight does; located transmitters become targets for raids and strike drones; it goes silent when drones come. It reacts to being jammed. Easy uses none.

**Tests:** `ItsJammerGoesWithTheAssault`; `ItHuntsWhatItHasLocated`; `ItKnowsOnlyWhatItsDetectorsFound`.

**Done when** `duel --check=3` holds, and the figures with and without electronic warfare are reported. Three rounds at most. **Your check:** a battle on Hard.

**Touches:** `Ai/*`, `ai.json`. AI_OPPONENT.md.

**As built (2026-12-23).** `ElectronicWarfare` in `Ai/`, figures under `electronic` in `ai.json`, rules in AI_OPPONENT.md section 9. At most two jammers and two signals-detection vehicles, out of plenty only, on top of
the groups' plans; Easy uses none. It needs the technologies Signal discipline and Sensor fusion (F3), so battles on their own play exactly as before: `duel --check=3` gives the same figures.
With both technologies on both sides `--check=3` holds too, and the open duel checks give 4 at 2 of 8, 5 at 2 of 16, 6 at 0 and 1 of 16.
With it against without it, 32 battles: no difference beyond chance (2 won against 1, 29 undecided), and no raid went for a transmitter. A bolder variant made no measurable difference and isn't kept.
In a campaign the computer still never owns either vehicle: F4 has to make it build and send them.

---

# F. First energy technology

## F1 Hybrid and electric drives

**Sonnet, high.** DESIGN.md 8.5 settles the rules; the work is in every place that assumes fuel.

**Read:** DESIGN.md 8.5; `BattleSim.Fuel.cs`, `BattleSim.Tenders.cs`, `BattleSim.Supplies.cs`, `BattleSim.Economy.cs` (power), `units.json`.

**Build:**
1. Variants as vehicles of their own that share everything but drive, cost, crew and signature with their base (`variantOf` in `units.json`), by question 6.
2. **Hybrid:** 40% less fuel, more electronics. **Electric:** charge instead of fuel, two thirds of the range, slower to fill, more electronics, copper and rare earths. An empty battery crawls like an empty tank.
3. **Charging station:** fills vehicles in its base's reach with power from the grid. When power is short, factories go first. **Battery carrier:** a tender with charge.
4. **Signature:** how far away a vehicle is noticed, by drive: diesel 1, hybrid 0.9, electric 0.75.

**Settled:** charge isn't a good. Diesel vehicles stay exactly as they are.

**Watch for:** code that names vehicles by id (`"recon_vehicle"` in `Forces.cs` and `Logistics.cs`; the campaign's are F2's); company slots and repairs that should take a variant wherever they take its base.

**Tests:** `AnElectricVehicleUsesNoFuel`; `ItChargesFromTheGrid`; `NoPowerNoCharge`; `ABatteryCarrierFillsItsCompany`; `AVariantCountsAsItsBase`; `QuietVehiclesAreSeenLater`; `DieselIsUnchanged`.

**Done when** a company of electric robots fights a battle without any fuel, headless. **Your check:** none; F2 shows it.

**Touches:** the files named, `Defs.cs`, `BattleSim.Fog.cs`, `BattleSim.Network.cs`, `buildings.json`, `BattleState.cs`, the two files of `Ai/`.

## F2 Solar, and charging on screen

**Sonnet, high.** One new building, its place on both layers, and the interface for F1.

**Read:** DESIGN.md 8.5; CAMPAIGN.md 4.4; UI_GUIDE.md; `BattleSim.Economy.cs`, `CampaignSim.Facilities.cs`, `CampaignSim.Upkeep.cs`, `Hud.Fight.cs`, `Hud.Build.cs`.

**Build:**
1. **Tactical solar with storage:** a large, fragile field that gives steady power and keeps some for later. No fuel.
2. **In the campaign:** electric vehicles use no fuel; charging them burns a third of what the diesel version would use, as generator fuel, and nothing where the region has solar. Solar is a facility for regions and stays there.
   A variant counts as its base where the campaign names a vehicle by id (`StrategicAi.Economy.cs`, `CampaignSim.Forecast.cs`).
3. **On screen:** a charge bar where the fuel bar is, icons for drives, "needs power" on the station, the variants grouped under their base in the build menu, and an operation's fuel and power needs in its window.

**Tests:** `SolarNeedsNoFuel`; `StorageCarriesAShortage`; `AnElectricForceNeedsLessFuelBrought`; in-game: build, charge, read the bar.

**Done when** the interface checklist is met, with screenshots. **Your check:** a base on solar with electric vehicles.

**Touches:** the files named, `Defs.cs`, `buildings.json`, `campaign/rules.json`, `campaign/descriptions.json`, `CampaignRules.cs`, `CampaignScreen.Military.cs`, `Models.cs` (gray boxes). DESIGN.md 8.5.

**As built (2026-12-23).** The solar field makes 8 power and stores what nobody uses; stored power goes before generators' fuel. In the campaign it stands in regions only, spares its industry's fuel
and charges electric vehicles there. In a plant's panel the drives share one place, switched in its corner (the battery carrier shares the tanker's). Charge has its own bar, badge and warning.
The build bar's places are narrower with more than five buildings in a group. Save version 29. All headless tests and in-game sections pass.
Checked on 2026-12-23: `campaigns --check` and `duel --check=3` give exactly the figures from before it. The computer doesn't build solar fields; that belongs to F4.
Tests: `SolarNeedsNoFuel`, `StorageCarriesAShortage`, `AnElectricForceNeedsLessFuelBrought`, `SolarStandsInRegions`.

## F3 The technologies

**Haiku, medium.** A few lines of data in a format with limits and tests, as in 4D. Prompts must stay under 100,000 tokens.

**Read:** `game/data/tech.json`, PHASE4.md 4D, the test of the tree in `CampaignTests.cs`; nothing else but the ids below.

**Build:** no new technologies. The tree has a fixed shape (two, two and one in each branch, held by a test), and its names already fit. They keep what they do today, get `unlocks`, and say so in their texts:

| Technology | Tier | Unlocks |
|---|---|---|
| Signal discipline | 2 | Jammer vehicle |
| Sensor fusion | 2 | Signals-detection vehicle |
| Hybrid drives | 1 | Hybrid variants |
| Tactical solar | 1 | The solar field |
| Battery storage | 2 | Nothing new; the solar field stores more, if the format can say it |
| Electric drive | 3 | Electric variants, charging station, battery carrier |

Report the turn by which a nation can have each. Electric drive is late for light vehicles that DESIGN.md wants first; if that is past turn 20, report it, don't move it.

**Stop and ask** if something can't be said in the format.

**Tests:** the existing ones for the tree, and `EveryNewVehicleHasATechnology`; `NothingFromBeforeIsLocked`.

**Done when** `campaigns --check` shows no line clearly worse. **Your check:** the tree in the game.

**Touches:** `game/data/tech.json`, and `CampaignScreen.Research.cs` only if it doesn't show unlocks yet.

**As built (2026-12-23).** As in the table; battery storage lets solar fields store a fifth more. Earliest turns: tactical solar and hybrid drives 4, sensor fusion 11, battery storage and signal
discipline 12, **electric drive 32**. That is past turn 20, and after the end of a short war, so the first electric vehicles come late. Reported, not moved: for the user to judge at the playtest.
A battle without technologies (sandbox, skirmish, duels) can't make the new vehicles or buildings; tests ask for them with `Bare("electric_drive")`. A custom battle with all technologies shows everything.

## F4 The opponent goes electric

**Opus, high.** Two computer players have to see when a change of drive pays.

**Read:** AI_OPPONENT.md 7; `Quartermaster.cs`, `Power.cs`, `Income.cs`, `StrategicAi.Economy.cs`, `StrategicAi.Army.cs`; F1's and F2's notes.

**Build:** in battles it makes variants where it has the power and the goods, with charging stations before them, and doesn't mix one company beyond what its tenders can fill. In the campaign it researches and builds them by its shortage: fuel short, so electric; electronics short, so not.
It also has to learn to build and send vehicles without a weapon: today it skips everything whose strength is 0 (`StrategicAi.Economy.cs`, `.Army.cs`), so it would never own a jammer, a signals-detection vehicle or a battery carrier.

**Tests:** `ItBuildsAChargingStationFirst`; `ItDoesntStrandAnElectricCompany`; `TheStrategicAiElectrifiesWhenFuelIsShort`; `TheStrategicAiBuysSomeUnarmedVehicles`.

**Done when** `duel --check=3` holds, and electric vehicles are seen in at least a quarter of wars that pass turn 30. Three rounds at most. **Your check:** its timeline after a late battle.

**Touches:** `Ai/*`, `ai.json`, `StrategicAi*.cs`, `campaign/ai.json`.

**As built (2026-12-23).** Battles: `Drives` in `Ai/`, figures under `drives` in `ai.json`, rules in AI_OPPONENT.md section 7. Campaign: `ChooseDrives`, `Solar`, `Support` and `SendSupport` in the strategic AI, rules in CAMPAIGN.md section 11.
- **Found and mended:** in the campaign a hybrid used as much fuel as a diesel vehicle, because upkeep went by the size of the tank. It now uses 40% less, as in a battle.
- `duel --check=3` gives the same figures as before, as battles on their own have no technologies. The twelve campaign battles have the same winners. `duel --tech=ID,ID` gives both sides technologies:
  in 8 battles of 60 minutes with the four energy ones, 8 of 16 sides made electric vehicles, and those had an empty battery at most 2.5% of the time.
- 800 wars at equal levels and 800 of Hard against Easy, seeds 1 to 800: electric vehicles in 254 of 897 that pass turn 30 (28%), first in turn 37; hybrids in nearly all; jammers in 108 of the 897.
- Hard beats Easy in 553 of 800 with it and 587 without (needs three quarters, 600; missed without it too). Less time in the plants, fewer such vehicles, or support research in one slot only made no difference beyond chance and aren't kept.

---

# S and G. Small things and closing

## S1 Small things

**Sonnet, medium.** Four separate small faults, each with a known place.

**Build:**
1. Vehicles sent to a force in the turn it attacks bring fuel and ammunition for the attack, if the way has room (`Deploy` in `CampaignSim.Supply.cs`). The warning in the interface goes. The AI gets the same.
2. The known gaps of UI_GUIDE.md section 13: the font of names in the world, icons with counts in the battle result, tooltips that cover their neighbors.
3. The headless suite back under 20 seconds: find what takes the time (the map tests over many seeds, by O4's notes) and make it faster without testing less.

**Tests:** `VehiclesSentToAnAttackBringItsGoods`; in-game: the result screen.

**Done when** the suite's time is reported before and after. **Your check:** the result screen.

**Touches:** `CampaignSim.Supply.cs`, `CampaignScreen.Military.cs`, `Hud.Result.cs`, `BuildingsView.cs`, `LogisticsOverlay.cs`, `Widgets.cs`, `Tests.cs`. UI_GUIDE.md 13.

## G1 Played battles against computed ones

**Opus, high.** Every figure moves the others, and the answer decides whether fighting yourself is worth it.

**Read:** CAMPAIGN.md 10; `AutoResolve.cs`, `CampaignBattles.cs`, `Clash.cs`; all "As built" notes.

**Do:** fight the same operations both ways between two commanders, at several strengths, supplies and technology levels, and compare who wins and what it costs. Bring the computed result closer, with its cover for industry, bunkers and supply. Look at how long battles last against their limits, and
report it; the limits are the user's. At most three rounds.

**Done when** the two ways agree on the winner in most battles that aren't close, neither is clearly cheaper, and the user has played a short war to its end. **Your check:** that war.

**Touches:** `AutoResolve.cs`, `campaign/rules.json`, the runners.

**As built (2026-12-23).** `campaigns --battles` now also works each battle out 60 times and compares winners and losses. Two rounds of three; about 110 battles each time, of all four kinds, from turns 1 to 36, computers on both sides.
- **Losses:** in a battle the beaten side's fighting vehicles are nearly all destroyed; worked out it lost only a third. It now holds out until 70% are lost (40% before) and loses 40% of the rest when driven off (10%).
- **Free supply:** a battle gives both sides goods for nothing, a fight worked out gave none, so raids without supply were rated at 0 to 8% and then won. The free goods now count, always as many: they carry a raid, not an army. A flat third for everyone was tried first and rated large armies without supply at 100%, so it isn't kept.

| Attacks and defenses the attacker should win | Before | Now | Played |
|---|---|---|---|
| Share the attacker loses | 4% | 5 to 6% | 11 to 16% |
| Share the defender loses | 32% | 58 to 62% | 96% |

- **Winner:** where the odds aren't close (under 25% or over 75%) both ways agree in 93 of 102 battles, 94 of 105 before. Before, raids without supply were most of the misses; now 7 of the 9 are raids that ran out of time.
- **Fighting yourself** still destroys more of a beaten enemy and costs more vehicles. Neither is clearly cheaper.
- **Length against the limits (the user's to judge):** the middle attack takes 16 of its 90 minutes, a defense 15 of 45, a raid 10 to 11 of 30. Of the 10 raids that failed, 6 had destroyed two of the three bases when the time ran out. Three attacks of 23 ran the whole 90 minutes.
- `campaigns --check`: Hard beats Easy 275 of 400 (needs 300; 269 after F4); every other limit holds.
- `AnUnsuppliedForceFightsPoorly` now shows it at two to one instead of four to one, because of the free goods.
- The short war to its end is the user's part, in the playtest.

## G2 Closing the docs

**Haiku, medium.** Go through DESIGN.md, CAMPAIGN.md, UNITS.md, AI_OPPONENT.md, UI_GUIDE.md, README.md and CLAUDE.md, one at a time, and make "Built so far" and "Not yet" agree with the notes here. Report contradictions between code and docs; don't decide them.

---

# Risks, and what to cut

| Risk | What is done about it |
|---|---|
| **The phase is too large.** 25 tasks, and E and F are new systems | A to D alone meet the finish line. Decide after playtest 2 whether E and F go on |
| **Supply spirals.** The loser has worse supply, so it loses again | The floor in question 2; D4 looks at how often a war turns |
| **Saved bases and changing maps** | Terrain and levels are finished before B3, and a test holds the ground of all 28 regions still |
| **The commander eats the time**, as before | Three rounds, then the figures go to the user. C1 aims at arriving in time, not at winning |
| **A battle on Hard becomes unwinnable** once industry, bunkers and supply help the defender | `campaigns --battles` after each of A3, A4 and C1; G1 at the end |
| **More vehicles mean more to balance** in F | Variants change drive, cost and signature, nothing else |
| **Merges that fit but don't work together** | The battle that is started, saved and loaded at the end of each wave |

**Cut or move first, in this order:**

1. F4, then all of F, to Phase 6, which has energy anyway. This is what shortens the phase most. The part of F4 about vehicles without a weapon then goes to E3, or the computer never has jammers in a campaign.
2. E3, keeping E1 and E2 for the player's side only in custom battles; then all of E.
3. C4's custom battles, keeping the short war.
4. Bunkers in A4.

Not to be cut: A1 to A3, B1 to B3 and C1. Without them the finish line isn't met.

---

# Progress

Wave 1 was finished on 2026-12-22: 318 of 318 headless tests in 19.7 s, all in-game sections pass. Wave 2 is under way.

Tick a task when it is merged into `phase-5` and its tests pass. **Seen** is for the user.

| Wave | Built | Seen |
|---|---|---|
| 1 | [x] A1 · [x] D2 · [x] S1 | |
| 2 | [x] A2 · [x] C2 · [x] C3 | [ ] Playtest 1 |
| 3 | [x] A3 · [x] A4 · [x] C1 | |
| 4 | [x] B1 · [x] B2 · [x] B3 | [ ] Playtest 2 |
| 5 | [x] D1 · [x] D3 · [x] E1 | |
| 6 | [x] D4 · [x] E2 · [x] F1 | |
| 7 | [x] E3 · [x] F2 | [ ] Playtest 3 |
| 8 | [x] C4 · [x] F3 | |
| 9 | [x] F4 | |
| 10 | [x] G1 | [ ] Playtest 4 |
| 11 | [x] G2 | |

## As built

What later tasks must know, added at each merge.

**A1 Groundwork.** All figures equal those of wave 0, line for line.
- Setup: `EnemyTech` (unset: the same as `Tech`; empty: none), `Structures` (with `Tag`; exact place by `X`/`Z`, or `At`/`Side`), `Roads`, `PlayerRaided`, `Region.RoadLevel`/`RailLevel`, and `Total` and `Source` on a supply line.
  Not read yet: `EnemyTech`, `PlayerRaided` and the two levels. A line with a `Source` is kept when the home economy's lines are rolled. Structures don't count as a raid's targets.
- Result: `Goods` and `EnemyGoods` (Used = Started + Arrived + Produced + Granted - Left; what is in tanks and magazines counts as used), `Arrivals` by line, `Structures` (health 0 when destroyed), `EnemyBuildingsLost`,
  `Roads`, `Bridges`.
- Anything new that gives a side goods from nowhere must add them to `Account(owner).Granted`, and anything that makes goods to `Produced`, or the sums stop adding up.
- Empty calls wait for: A2 in `Battle.Tech.cs`, B2 in `Battle.Damage.cs` (`BattleDamage`), B3 in `Battle.Structures.cs` (`BattleStructures`, `KeepStructures`, `StructuresChangeHands`). B1 changes `SettleGoods` in `Battle.Goods.cs`.
- The raid rules (`CheckOutcome`, `RaidTargetsLeft`) are in `BattleResult.cs`.
- B2: neither entry points nor road cells can be destroyed in a battle, so only `Bridges` can show wrecked roads.
- B3: restored roads are known to the player only. A structure whose exact place is taken or blocked stops the battle from starting, so whatever should give way must be removed first.

**D2 Crew pay.** `campaigns --check` against wave 0: ends on time 299 to **316** (passes now), hard beats easy 285 to 283, no long shortage 339 to 335, regions change hands 374 to 392; money left a side about 71,200 to 42,000.
- Figures: `crewPay` and `unpaidSupport` in `campaign/rules.json`, `payTurns` (turns of shortfall the AI keeps) in `campaign/ai.json`.
- `NationView.MoneyOutlook()` gives income, trade, pay and what is left. D1: it counts sales agreements as delivered in full. D3: pay comes before operations, so money for battle supplies must show in it and leave the next pay covered.
- `ReportKind` is saved as numbers: new kinds go at the end.
- Goods are still brought to a region's plant that stands still for want of pay.
- The money figure is in `CampaignScreen.Top.cs`; the money rules are in `CampaignData.cs`.

**S1 Small things.** Headless suite 30.6 s to **18.8 s**, with two tests more and none tested less. `campaigns --check` against D2: ends on time 316 to 324, hard beats easy 283 to 277 (needs 300, open),
no long shortage 335 to **366** (passes now). So one of the three known misses is left; these are the figures wave 2 compares with.
- Tests start battles on kept maps: `BattleSim.MapSource`, replaced only in the test runner's `Program.cs`. A new kind of field in `MapState` must be added to `Copy` in `MapCache.cs`; the tests fail until it is.
  `[Long]` marks a slow test, which then starts first.
- A planned attack's `Goods` rise when vehicles are sent to it in the same turn, by what those need.
- Text in the world (`Label3D`) needs `Font = Ui.Font`. Tooltips of a panel pinned to the foot of the screen stand above it by themselves.
- Not covered: a route too full to bring the extra goods.

**A2 Technology for each side.** `duel --check=3` equals wave 1 line for line; `bench` 1.88 and 2.38 ms (1.96 and 2.49 before); 322 headless tests in 18.9 s. Twelve campaign battles, now with both nations' technologies: the same winners, other losses (an attack 4 and 6 vehicles instead of 0 and 10, a raid 2 and 7 instead of 4 and 5).
- Figures always belong to a side: `StatsOf(unit)`, `StatsOf(building)`, or `StatsFor(owner)` by type. There is no `sim.Stats` any more. `IsTruck(type)` holds for both sides. The commander has `OwnStats` and `EnemyStats`, and `StatsOf` for its own and for contacts.
- `GameData.LockedBy` is the one rule for `unlocks`, used by the campaign and the battles. In a battle: `UnitLocked`/`BuildingLocked` give the refusal, `ResolvedStats.UnitNeeds`/`BuildingNeeds` the technology. The commander asks `CanMake`/`CanBuild`; new code that picks a type to make or build must ask too.
- `BattleTech` gives each side its nation's technologies. When several nations defend together, the enemy has those of the strongest there. The player's side always has the player's own, also when allies help.
- No technology unlocks anything yet, so the locks are tried with changed data only. A vehicle whose only plant is locked would still hold up an opening: data shouldn't do that.

**C2 Enemy raids can be played.** 325 headless tests in 19.8 s; the campaign section plays a raid both ways, with a save in the middle.
- `PlayerRaided` says whose bases `Goal.Raid` counts: `RaidTargetsLeft`, `RaidLeft` and `State.RaidTargets` are always the raided side's. `RaidersLeft` counts the armed vehicles an enemy raid came with; at 0 the raid is beaten, whatever the enemy has built since.
- C1: the raiders still play as in an even battle, so they don't go for the bases by themselves. The part of the garrison that meets them can be very small (3 vehicles against up to 20 in one case): look at that when the raiders know their goal.
- The in-game test stops the turn for a raid by itself (`RaidUs` in `InputTest.C2.cs`); any later test of enemy raids can use it.

**C3 Regions that differ.** 328 headless tests; the industrial maps are the same to the last tree. Share of the map by type: woods 33 to 38 % in forest and 3 to 5 % on plains (industrial 9 to 10 %), town 30 to 35 % in urban regions (elsewhere 2 % at most), water 17 to 25 % on a coast.
A frame takes 7.3 ms at worst (forest, close by, no vehicles about) against 4.3 on an industrial map.
- `GameData.Terrain[type]` (`TerrainDef.cs`, `terrain.json`) holds all figures; `ground` is gone from `campaign/rules.json`. `Hills` and `Water` are only the campaign's choice: a setup that names its own `Hilliness` and `Water` keeps them. C4: a custom battle only has to set `Region.Terrain` and take those two from there.
- A4: the sea lies along the south edge, as in the theater, from the southeast corner to somewhat past the middle; the shore differs by region. A port has to look for water at that edge.
- A4: in an urban region most of the middle is taken by houses, so whatever is placed there needs a wide search. Its edge comes to about 18 cells from a headquarters.
- Any change to the order in which the generator draws random numbers changes all maps; `IndustrialMapsAreUnchanged` catches it.
- With screenshots, the campaign section photographs all six types (`InputTest.C3.cs`) and prints their frame times.
- In-game tests set their own save paths at the start of `InputTest.Run`, before any section: a test that plays a campaign must never write the player's saves.

**Wave 2 as a whole.** All seven in-game sections pass; `campaigns --check` equals wave 1 (hard beats easy 277 of 400, needs 300, open); `bench` 1.92 and 2.43 ms. Duel checks before C3: 4 passes, 5 at 2 of 16 headquarters, 6 at 2 and 3 of 16 (C3 doesn't touch their maps).
The twelve campaign battles on Ashfields' new ground: the same winners, more fighting (attacks lose 14 and 15 vehicles instead of 4 and 6).

**A3 Supply from the campaign.** 334 headless tests in 22.9 s (over the 20 s guideline). `campaigns --check` equals wave 2. Twelve campaign battles: the same winners, other losses (the attack on Ashfields loses 5 and 2 vehicles instead of 14 and 15).
- `CampaignSim.SupplyOfBattle(attacker)` is the one function: goods at the start, rates, entry points and what is `Reserved`. It is pure. Its figures are in `campaign/rules.json`, `operations.battle` (`supply`, `leastSupply`, `mostSupply`).
- B1: nothing is taken from a stock yet. `Reserved` includes the attacker's brought goods, which `SettleGoods` already pays: settle one or the other. `Arrives` is for the battle's full length; go by the result's `Arrived`. `StartFree` and `RateFree` are never paid.
- Entry points: the map is always made for the same four; `EntrySpec.Opens` says what really comes in. Look them up by owner and kind, not by id: one can be missing, or be a port.
- All goods together, usually 88 a minute, floor 32: from about turn 12 more than half of all sides are at the floor (68 of 120), because the turn's own supply has used the links or the roads are wrecked. To judge in playtest 2, and D4 and G1 should look at it.
- G1: the forecast and auto-resolve count what was brought, not what goes on arriving, so a rich region helps a played battle more than one that is worked out.
- `CommanderSpec.GoodsBonus` is 0 in campaign battles: Hard's bonus is only in what its nation makes.
- With the screen off, Windows slows the game to about 10 frames a second and a raid check fails; start Godot with `--disable-vsync --max-fps 60` then.

**A4 What stands in the region.** 339 headless tests with A3 merged; the campaign and base sections pass. The twelve campaign battles with A3 and A4 together: the same winners as wave 2, with more losses for the defender (attack on Ashfields 14 and 22 vehicles instead of 14 and 15, raid 11 and 9 instead of 9 and 7).
A4 without A3 gave quite another picture (0 and 25, region taken): these are only four different battles, so a small change can turn one. Judge by several variations, not by one battle.
- Facilities and bunkers come from `CampaignSim.Battle.Ground.cs` (`Works`, `Bunkers`), roads and rails from `MapGenerator.Levels.cs`, places from `SitePlanner.cs`. Levels change only road cells and scenery, never the ground.
- B2: tags are `facility:<building id>`, `site:depot` and `site:diesel_generator` (these two stand for nothing in the campaign) and `fortification` (two bunkers a level). Buildings with the same tag share the facility's levels evenly. Compare with `StartHealth`, not with 1: it is 1 less the facility's damage, at least 0.05.
- B3: structures with an exact place go first and the generated ones look for free ground. Saved buildings may stand on a road or rail that a later level adds; only an occupied or blocked cell stops the battle.
- Raids: the site's own base doesn't count (`BattleSim.NoRaidTarget`), and its label says so.
- A bunker (`shelter` in `buildings.json`) lets 60% of the damage through to its side's vehicles within 48 m. Nobody fires at one without an order.
- The commander takes the region's mines and mills for its own opening's, and doesn't send home steel made there.
- Rail is scenery, also when A3 opens no rail entry. Ports aren't built. The site's generators start without fuel. Battles saved before this don't load.
- Buildings level the ground under them, so compare maps before anything stands on them (`BattleSim.MapSource`), as `EachSideHasAnEntryPoint` now does.

**C1 A commander that knows the goal.** 345 headless tests; `duel --check=3` equals wave 2 line for line, as battles without a goal play as before. 24 battles of each kind, a computer on both sides ("before" was played without A3 and A4, so not the same battles):

| Kind | Attacker reached the base, before and now | Attacker won, before and now | Middle length now |
|---|---|---|---|
| Player attacks | 12, 23 | 7, 21 | 15 min |
| Enemy attacks | 5, 24 | 1, 22 | 15 min |
| Player raids | 22, 24 | 5, 16 | 12 min |
| Enemy raids | 23, 23 | 1, 22 | 9 min |

- **For D4 and G1:** most of this is settled before anything is built. In 13 of the 24 enemy attacks the attacker has four times as many vehicles or more, and enemy raids often meet 2 or 3 vehicles (what of a garrison meets a raid is a campaign rule).
  Where the attacker is the weaker side it still fails (Ashfields on turn 1, 16 against 25: lost after 90 minutes). See first how a person fares in playtest 2.
- `Mission` (`Ai/Mission.cs`) says what the goal asks; its figures are `roles` in `ai.json`. E3 and F4: take groups from `Mission.Groups`, not `Forces.Groups`; a new role needs an entry under `roles`.
- `SideView.OfTheSite` tells the region's industry from the side's own buildings. B3: restored buildings of the player aren't the site's; decide whether they are in `State.Structures`, because raids, the opening and `NoRaidTarget` go by that list.
- `campaigns --battles` takes `--kind=attack|defense|raid|raided` and `--log=FOLDER`, and says when the attacker reached the base.
- Not fixed: a large force can stop at a waypoint for good in battles without a goal too; changing that would change the duels. In small battles the side with industry still has a few vehicles fewer at minute 10, cause unknown.

**Wave 3 as a whole.** All seven in-game sections pass; `campaigns --check` equals wave 2 (hard beats easy 277 of 400, needs 300, open); `bench` 1.89 and 2.36 ms, commander 0.064 ms. Open duel checks not rerun, as those battles have no goal: 4 passes, 5 at 2 of 16 headquarters, 6 at 2 and 3 of 16.
Headless suite 24 s on a quiet computer (wave 2: 20 s, measured one after the other), up to 40 s beside other sessions. The four seconds are A4's three tests over all 28 regions, and more to do in `EveryTerrainMakesAFairMap` and `EveryRegionCanBeFoughtOver`. Over the 20 s of the guideline: the next tasks add only light tests, and G2 looks at the map tests.

**B3 Buildings that stay.** 352 headless tests; `campaign` and `base` pass in the game; `campaigns --check`, the 12 battles and `duel --check=3` equal wave 3.

- Read saved buildings with `CampaignSim.StandingIn(region)`, not `RegionState.Built`: it is empty where the player's side doesn't hold the region. Roads (`BuiltRoads`) and bridges that aren't whole (`BuiltBridges`) stay whoever holds it.
- Restored buildings are in `State.Structures` with the tag `restored` (`BattleSim.Restored(id)`). They count as the player's own, start empty, and aren't targets in a raid: whoever has built more isn't easier to beat. The enemy has to find them, their roads and their bridges.
- One whose place is taken by an entry point sits the battle out and is kept. Its `Health` equals its `StartHealth`, so it counts as undamaged; so does industry that found no room beside the player's buildings.
- An enemy raid worked out by the computer takes the raid's damage (40%) from every saved building; one at zero is gone.
- Demolishing a restored building gives steel back and counts as `Granted`.
- F2: solar fields and charging stations are saved like any other building; stored charge isn't.
- Known: a player who walls off the whole map with buildings could keep the next battle there from opening. It can still be left to the computer.

**B1 Goods used and left.** 356 headless tests; the 12 battles equal wave 3. A check that wasn't kept found the goods balanced in 24 of 24 battles, captured regions among them.

- A side's goods are used up in this order: the free ones of the supply's floor, those from the stocks, those made in the battle. Free ones left over vanish; vehicles go home with their own loads.
- A beaten attacker, and a defender who loses the region, leave everything there, and the winner gets the capture share (40%). A raided side keeps its goods, whoever won; what a raider made there is lost.
- `SettleGoods` runs before `Aftermath` and leaves one stock too high until `Apply` takes `GoodsUsed` from it: don't read stocks of regions inside `BattleDamage`.
- **D3:** take bought goods out of `Arrived` before `SpentBy` sees them, or the stocks are charged for them too; what is left of them needs a rule of its own.
- **D4 and G1:** a played attack takes about 800 to 3,200 goods from the stocks of both sides together, far more than before; a raid can add up to about 420 through oil and ore dug up. Computed fights didn't change, so the two differ more now.

**B2 Raids and captures.** 

- A facility's buildings share its levels evenly, and repair carries over. All of the map's own bridges down is 60% transport damage; built ones don't count. Every two bunkers destroyed take a fortification level. A won raid that leaves industry alone burns 15% of the stock (`operations.played` in `campaign/rules.json`).
- Reports: `FacilityWrecked`, `BridgesWrecked`, `BunkersWrecked`, `StockBurned`. `OperationResult` has `BuildingsDestroyed`, `BridgesDestroyed`, `BunkersDestroyed`, `FortificationLost`.
- Added at the merge: retreating from an enemy raid costs at least what a raid that is worked out does, or leaving at once would have been the best defense.
- **D4 and G1:** the computer's raiders go for the bases, so its played raids mostly burn stock.
- Known: "Wrecked" in the region panel shows until the next turn ends; saved buildings that were destroyed aren't named in the report. No bridge has been downed or repaired in a real battle test.

**D1 Local nations buy.** `wants` in `nations.json`, `agreement.buyPrice` 1.1 in `market.json`, `economy.sellTurns` 2 in `campaign/ai.json`; `CampaignSim.IsSale(offer, nation)`.

- Sales are taken before a nation's own supply. After it was tried and made shortages worse (331 against 347).
- **D4:** "No essential good at nothing" fell below its limit of 350, mostly for steel, and is to meet it again; the order of sales and supply is D4's to decide. Money for sales comes from outside the game, buying from one local nation at 0.9 and selling to another at 1.1 is possible, and `MoneyOutlook` counts sales as delivered in full.

**E1 Jamming and detection.** `BattleSim.Signals.cs`; units `jammer_vehicle` and `signals_vehicle`; `signals` in `rules.json`; battle save version 27. One jammer and two detectors a company at most. A fix is off by up to 20%, at least 60 m, and is kept 2 minutes; even an exact one doesn't make a vehicle visible or attackable. `bench` and `duel --check=3` didn't change.

- **E2:** no button or key for silent mode yet. `SideView.Signals` is ready but the AI doesn't read it, and `SideView` says nothing of enemy jamming. The computer never builds or sends these vehicles; it may capture one. Raids leave them behind.
- **F1:** variants keep jammer and detector data; more than 12 plant buttons overflow. **F3:** both units are to be unlocked.

**D3 Money for battle supplies.** `CampaignSim.Battle.Bought.cs`; `buy` and `buyPrice` in `campaign/rules.json`, `army.buy` in `campaign/ai.json`; report `SuppliesPaid`; `BattlePause.Attacker` and `.Defender` hold what is bought and the money set aside. The battle layer needed no change.

- Bought goods count as used before those from the stocks, so buying spares the stocks; what is left over stays in the region like goods made in the battle.
- An operation takes the order along at any amount of money; it shrinks to what is there when the battle opens. The window shows the price in red then.
- The computer buys only as the attacker, and only when the forecast is at most 85%. In wars between two computers nothing is ever paid, so campaign figures move only by nothing or chance.

**E2 Electronic warfare on screen.** `SignalsView.cs`, `Hud.Signals.cs`; icons `jammed`, `silent`, `signal`; key M. UI_GUIDE.md section 7 has the rules.

- Jammed ground is hatched in the network overlay, which also opens for a selected jammer or detector. An enemy jammer that is only roughly located isn't hatched: nobody knows where its circle is. Its victims still show the sign.
- A company that is jammed is told of once, and again only after 20 seconds without it.
- Left out: radio dropouts in the voices. They need new recordings or effects for each voice.

**F1 Hybrid and electric drives.** `BattleSim.Charge.cs`; `variantOf` in `units.json` (a variant states only what differs); `signature` in `rules.json`; building `charging_station`, unit `battery_carrier`; battle save version 28.

- Charge is its own figure on a vehicle (`Unit.Charge`), so everything that reads fuel sees zero for an electric one. `Data.BaseOf` and `Data.Suits` say what counts as what: a variant fills a place meant for its base, never the other way round. A technology that names a vehicle also helps its variants.
- A station gives 1.5 charge a second for 12 power, a whole generator's worth, and at most 0.5 to one vehicle. It draws only what is asked of it, and only what the factories leave. An electric robot fills up in 12 seconds, a diesel one in 2.
- Battles without variants came out line for line as before (`duel --check=3`, `campaigns --check`); `bench` didn't move.
- **F3:** nothing is locked yet. **F4:** the strategic AI skips variants (`SetLines` in `StrategicAi.Economy.cs`), the commander never orders them, and its supply checks count fuel only.
