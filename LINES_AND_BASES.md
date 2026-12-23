# Lines and bases: power lines, pipelines and stronger bases

Status (2026-12-23): **approved by the user, nothing is built.** Work starts only when the user says so; the approval is not that word.

**Goal:** power and fuel can reach a base without trucks, at the price of something the enemy can cut; and a base is a position worth attacking, without making battles slower.

**Where it fits:** after Phase 5 is playtested and in `main`, before Phase 6. Phase 6 builds on it (see [Effects on Phase 6](#effects-on-phase-6)).

**Decided by the user on 2026-12-23:** both ideas, with the changes recommended in the discussion. Everything under *Rules* follows from that.
**Every figure is a starting value** in the data files, to be measured in task Z1. The four [questions](#questions-for-the-user) stand as recommended.

## At a glance

| Milestone | Tasks | What the player gets |
|---|---|---|
| **L. Lines** | L1 to L5 | Bases that share power, fuel and crude oil through pipes, and an opponent that builds and cuts both |
| **B. Bases** | B1 to B6 | Guard towers, aerostat, transmission tower, supply radius upgrades, barriers |
| **Z. Closing** | Z1, Z2 | Measured figures, current docs, one playtest |

13 tasks. No paid 3D models: every new thing starts as a gray-box model.

---

# What the code does today

Checked at `775c757`.

| Subject | Today | Consequence |
|---|---|---|
| Power | `BalancePower` works for one base and the buildings in its radius. Stations get what factories leave | It has to work for a group of bases. One base alone must give the same figures as now |
| Remote mines and wells | Run at full speed without any grid | Stays so |
| Roads | Single cells of 8 m (`MapState.RoadCells`), laid by engineers through `RoadWork`. Only bridges can be destroyed | Lines are laid the same way. They are the first thing along a road that can be cut |
| What stays in a region | Buildings while the player holds it; roads and bridges always | Lines and upgrades can be saved the same way |
| Forward operating bases | Radius 72 m, sight 250 m, 4 power, **no command coverage** | Coverage there is new |
| Headquarters | Radius 128 m, sight 300 m, command coverage 500 m, 8 power, 6,000 health | |
| Weapons | Tank 220 m, recon vehicle 180 m, armed robot 130 m. A recon vehicle sees 400 m | Barriers can't stop tank fire. A tower's range decides who can attack it |
| Raids by the opponent | Trucks seen on a road are its best target (100), then forward operating bases (90) and remote mines (80) | Without a change, lines would simply be safer than trucks |
| Copper | None at the start of a campaign battle, usually 2 a minute from home | Even a low price makes power lines a decision |
| Battle length | Between two computers half the attacks end within 16 minutes, raids within 11. 6 of 10 failed raids ran out of time with two of three bases destroyed | Stronger bases must not add to that |

---

# Rules

## 1. Lines in general

- **Placing** works like a supply line: choose a start and an end building. The line follows the shortest way over **existing** roads. Without a connection nothing is built, and an alert says so.
- **Existing lines are used** wherever a fitting one lies on the way. The preview shows new sections, shared sections and the price before the click.
- **Engineers build it,** section by section. A section is at most 10 road cells (80 m).
- **Room on a road:** for each side one power line and two pipes.
- **Damage:** each section has its own health. A broken one interrupts the line there. Engineers repair it for part of its price.
- **Bridges:** when a bridge falls, the sections on it break. They can be repaired once the bridge stands.
- **Alert:** one for each cut, not for each section. Pressing it goes there, as with other alerts.
- **The enemy's lines** are seen and remembered like its buildings. Vehicles fire on a line only when ordered to, as with bunkers, so that nobody wastes ammunition on wire.
- **Demolishing** gives back the same share as for buildings.

| | Power line | Pipe |
|---|---|---|
| Price for 1 km | 12 copper | 60 steel (a road costs about as much) |
| Over water | 4 times, like a road | 4 times |
| Health of a section | Low: a recon vehicle cuts it in seconds | Higher |

## 2. Power lines: one grid

- Bases joined by whole power lines are **one grid**. Every source on it counts for every base on it. A cut splits it at once.
- **Order of use** as now: built-in and solar, then stored power, then generators. Generators share the load evenly, and each burns the fuel of its own base.
- **Solar fields** (and later reactors) also work outside a base when a power line reaches them. Factories still need a base.
- **Priority:** each base is high, normal or low; normal at first. In a shortage high is served first. Within one base the order is: aerostat and transmission tower, then factories and pumps, then
  charging stations. So a high base at the front keeps charging while factories in the rear slow down.
- **Switch:** a base can be taken off the grid and put back, without touching the line.
- **The top bar** shows a grid's figures when one of its bases is selected, and names the bases on it.

## 3. Pipelines

- A pipe carries **fuel or crude oil, one way**, from a base, a remote well or an entry point to a base. Fluid and direction can be changed.
- **Delivery is instant, but limited:** at most 60 a minute for each pipe. A second pipe doubles it. Home usually sends 20 to 24 fuel a minute; a tanker holds 40.
- **Shared sections** share that limit evenly among the lines that use them.
- **What it takes:** only what tankers could take too, so a base keeps the fuel for its generators. It stops when the receiving base is full or has reached its maximum.
- **Pumps** draw 4 power at the start of the line, or at its end if the start has no base. In a shortage they slow down like factories. They never stop entirely, because every base has some power of
  its own: otherwise a base without fuel couldn't pump the fuel that would end it.
- **Changing fluid or direction** first highlights every line and base that shares sections with it, then asks.

**Why trucks stay useful:** they carry solids, need no steel in advance, go round a broken bridge and can be moved in a minute.

## 4. Base upgrades

What was asked, and how it is built:

| Asked for | Built as |
|---|---|
| Barriers and entry control points | A ring at the edge of the supply radius, open at every road |
| A larger, stronger perimeter | Two separate upgrades: **defenses** (levels 1 to 3) and **supply radius** (levels 1 and 2) |
| More command coverage | The **transmission tower**, not the ring |
| Guard towers | Buildings on the ring, limited by the level of the defenses |
| Aerostat | A building, one for each base |

They are separate because a larger supply radius makes bases, roads and convoys less necessary. It grows least and costs most.

| | Headquarters | Forward operating base |
|---|---|---|
| Defenses at the start | Level 1 | None |
| Guard towers at level 0, 1, 2, 3 | –, 4, 6, 8 | 0, 2, 3, 4 |
| Supply radius at level 0, 1, 2 | 128, 144, 160 m | 72, 84, 96 m |
| Command coverage, with a transmission tower | 500, 750 m | 0, 350 m |

- **Prices:** steel for barriers and towers; steel, parts and electronics for the rest. Supply radius of a headquarters is the most expensive single thing in a battle.
- Upgrades take engineers and time. The base works on meanwhile.

## 5. Barriers

- **They slow and shelter, they don't seal.** Any vehicle can cross at a quarter of its speed, and a tank flattens the section it crosses. So nobody is ever locked in or out.
- **Gaps at every road,** also at roads built later. A gap is wide enough for two convoys to pass.
- **Shelter:** the base's vehicles within 24 m behind a standing section take 30% less damage from outside. It doesn't add to a bunker's.
- **The ring leaves out** water, buildings and steep ground. Building there later removes the section.
- **A larger radius** gets a new ring; the old one stands until that is finished.
- **Name:** "earth-filled barriers". No brand names.

## 6. Towers, aerostat, transmission tower

| Building | Does | Weakness |
|---|---|---|
| **Guard tower** | Range 200 m: more than recon vehicles (180) and robots (130), less than tanks (220). Fires with the base's ammunition | Silent without ammunition; tanks and strike drones outrange it |
| **Aerostat** | Sees 400 m, as far as a recon vehicle. A headquarters sees 300 m, a forward operating base 250 | 3 power; seen from 600 m, so it gives the base away; its winch is an easy target |
| **Transmission tower** | Coverage as in the table above | 4 power; signals vehicles locate it from farther away; jammers work on it as on any transmitter |

**A base should buy time, not win alone.** With full defenses and nobody home, a forward operating base should hold a raid up for a few minutes, not beat it.

Cutting a base's power line takes away its aerostat and transmission tower unless its own power is enough. That is meant as the attacker's answer to a strong base.

## 7. In the campaign

- **Lines** stay in a region like buildings: while the player holds it, with their damage.
- **Upgrades** of a forward operating base stay with it. Those of a headquarters stay only if it stands in the same place next time, which it doesn't when an attack becomes a defense.
- **Fights left to the computer** count standing defenses as cover for the defender.

---

# Dangers, and what limits them

| Danger | Limit |
|---|---|
| Battles get longer or can't be won | Z1 compares with Phase 5: half the attacks over in 16 minutes, raids in 11. **If either grows by more than a quarter, or attackers likely to win do so clearly less often, defenses are weakened** before anything else is tuned |
| Lines replace trucks | Limited flow, a price in advance, one cut stops everything. Z1 counts how much still goes by road |
| Power lines make pipes pointless | Generators in the rear can power the front, but vehicles and refineries still need fluids. If hardly anyone builds pipes in Z1, their price falls |
| The computer opponent is left behind | L4 and B5 belong to the milestones. Nothing is finished before the opponent uses it and attacks it |
| One shortage slows every base | Priority and switch. New connections are announced with the grid's figures before the click |
| Traffic jams at the gaps | B4 is a trial with its own stop: if convoys are more than 5% slower, barriers are changed or left out |
| Slower simulation | Grids and flows are worked out only when something changes, or once a second. `bench` after L1, L2, B1 and B4 |
| Too much to look after | Everything works without setting priorities. One alert for each cut |

---

# Tasks

Models as in [PHASE5.md](PHASE5.md): Sonnet for rules that are written down, Opus for the opponent and balance.

| Task | Model | Needs |
|---|---|---|
| **L1** Lines and the shared grid | Opus, high | Phase 5 in `main` |
| **L2** Pipelines | Sonnet, high | L1; tankers for liquids |
| **L3** Lines on screen | Sonnet, high | L2 |
| **L4** The opponent and lines | Opus, high | L2 |
| **L5** Lines in the campaign | Sonnet, medium | L2 |
| **B1** Guard towers and the upgrade levels | Sonnet, high | Factory upgrades |
| **B2** Aerostat and transmission tower | Sonnet, medium | L1, B1 |
| **B3** Supply radius | Sonnet, medium | B1 |
| **B4** Barriers | Opus, high | B1, B3 |
| **B5** The opponent and bases | Opus, high | L4, B2, B4 |
| **B6** Bases in the campaign | Sonnet, medium | L5, B4 |
| **Z1** Balance | Opus, high | All of the above |
| **Z2** Docs | Haiku, medium | Z1 |

**Needed first, being built now:** tankers for liquids (L2 rests on fuel being a liquid) and factory upgrades (B1 uses the same way of upgrading a building).

## L1 Lines and the shared grid

- **Build:** sections along road cells with owner, kind, health and engineers' work; finding the way over roads with existing lines free of charge; damage, bridges, repair, demolition; groups of bases; power balanced for a group with priority and switch; solar fields outside bases.
- **Touches:** a new `BattleSim.Lines.cs`, `BattleSim.Economy.cs` (`BalancePower`), `BattleSim.Charge.cs`, `BattleSim.Engineers.cs`, `BattleSim.Bridges.cs`, `BattleState.cs`, `rules.json`, `SaveGame.cs`.
- **Tests:** a base alone plays exactly as before; two joined bases share; a cut splits them the same second; priority in a shortage; a fallen bridge; no road, no line; only missing sections are paid for; save and load.
- **Done when:** duels without lines give the same figures as before.

## L2 Pipelines

- **Build:** rules of section 3. Orders to change fluid and direction, with the list of who is affected.
- **Tests:** the limit, alone and shared; two pipes; nothing is lost or made; generators keep their fuel; a base without fuel starts again by itself; reversing; a well and an entry point as start.
- **Done when:** a base can live on pipes alone, and one cut shows within a minute.

## L3 Lines on screen

- **Build:** placing with preview and price; both lines in the world and in the supply view (L); a panel for the selected line; the grid's figures, priority and switch in a base's panel; alerts. Colors and components from UI_GUIDE.md.
- **Tests:** in-game `base`: place, share, refuse without a road, reverse, cut, go to the alert.
- **The user:** can you see at a glance what is connected to what?

## L4 The opponent and lines

- **Build:** it lays a power line or pipe when that is cheaper than the trucks it replaces; repairs cuts and guards places that are cut often; raids known lines, best near bridges and where one cut separates most.
- **Watch for:** its fuel, which already depends on enough tankers. A cut pipe must bring the tankers back.
- **Tests:** it builds one, repairs one, cuts one it has seen, and none it hasn't. `duel --check=3`, and the open duel checks in one line.

## L5 Lines in the campaign

- **Build:** saved and restored as in section 7; the technology, if question 1 says so; the region's panel lists them.
- **Tests:** a line comes back with its damage; a lost region has none; old campaign saves are refused with a clear message.

## B1 Guard towers and the upgrade levels

- **Build:** levels for a base's defenses and supply radius as data, paid and built like factory upgrades; towers that stand on the ring's line, their limit, their fire and ammunition.
- **Tests:** a tower beats two recon vehicles and loses to two tanks; none without ammunition; the limit; save and load.
- **Watch for:** the level only allows towers until B4 adds the barriers.

## B2 Aerostat and transmission tower

- **Build:** rules of section 6, with power as the first claim within their base.
- **Tests:** sight and coverage come and go with power; the aerostat is seen from farther; detectors and jammers.

## B3 Supply radius

- **Build:** larger radius as an upgrade. Buildings, sites and deposits that come into reach join the base.
- **Watch for:** two bases that overlap: a building stays with the one it had. A mine that comes into reach ends its own supply line.
- **Tests:** both of these; the loss of a base with a larger radius.

## B4 Barriers

- **First a trial:** the ring as data only, then a test with a busy base: 10 convoys in and out and a company passing through. **If it costs more than 5% of what is delivered, stop and report** instead of building the rest.
- **Build:** rules of section 5; models for the sections and the entry control points at roads.
- **Touches:** `MapState.cs` (`Cost`), `BattleSim.Movement.cs`, `BattleSim.Combat.cs`, `BuildingsView.cs`.
- **Tests:** nobody is locked in; a new road opens a gap; a tank flattens a section, a truck doesn't; shelter only against fire from outside.

## B5 The opponent and bases

- **Build:** it upgrades and arms bases that are attacked or near the front, when it has goods to spare; judges a base's defenses before a raid or an assault; brings tanks or strike drones against towers; cuts power first where that is worth it.
- **Tests:** raiders avoid a base with towers they can't beat; an assault still wins. `duel --check=3`, `campaigns --battles`.

## B6 Bases in the campaign

- **Build:** saved as in section 7; defenses count as cover in `AutoResolve` and the forecast.
- **Tests:** both layers favor the same side with and without defenses, in the way of Phase 5's G1.

## Z1 Balance

- Run `campaigns --battles` for all four kinds, 24 seeds each, `campaigns --check` and duels, before and after. Compare length, winner, losses, share of goods by road, and what was built. At most three rounds of changes.
- **Report:** the figures against the limits in *Dangers*.

## Z2 Docs

- DESIGN.md (economy and energy, bases), CAMPAIGN.md 12, AI_OPPONENT.md, UI_GUIDE.md, README.md. The orchestrator checks it.

---

# Order

| Wave | Tasks | Afterwards |
|---|---|---|
| 1 | L1 | |
| 2 | L2 · B1 | |
| 3 | L3 · B3 | **Stop 1:** the user plays with lines, against an opponent that doesn't use them yet |
| 4 | L4 · B4 (trial, then the rest) | |
| 5 | L5 · B2 | **Stop 2:** the user looks at a fortified base |
| 6 | B5 | |
| 7 | B6 | |
| 8 | Z1 | |
| 9 | Z2 | **Stop 3:** one attack, one defense and one raid; then the user decides about `main` |

- Run as in [PHASE5.md](PHASE5.md), *How it is run*: one session and one worktree for each task, an integration branch, checks after each merge.
- L4 and B4 both need duels, so they take turns with the lock.
- **Lines are worth having alone.** After wave 5 the work can stop without barriers, B5 and B6. Then B1's towers need a small part of B5.

# Effects on Phase 6

`PHASE6.md` is still on its own branch and isn't changed here. To take over there:

| Phase 6 task | Effect |
|---|---|
| **E1** Reactors | A reactor can stand safely in the rear and serve every base, so its output has to fit a whole grid. It works outside a base, as solar fields do here |
| **C3** Relay mast vehicle | Stays, as the mobile version of the transmission tower |
| **G2** Air defense | Its air defense building can take a tower's place on the ring, and can shoot down an aerostat |
| **I1, N3** Opponents, technology trees | Build on L4 and B5. New technologies here have to fit into both trees |

# Questions for the user

The plan was approved without separate answers, so the recommendations hold unless the user says otherwise. Ask once more before L5 (question 1) and B1 (question 2).

| # | Question | Recommended |
|---|---|---|
| 1 | Are lines there from the first battle, or researched in the campaign? | Pipes from the start, power lines by a technology of the first tier. An army without fuel lines should be a reward for research |
| 2 | Is a tower's crew paid like a vehicle's? | No: ammunition and its price are enough |
| 3 | Do these come before Phase 6? | Yes, because reactors and the relay mast build on them |
| 4 | Should the playtest have three stops, or one at the end as in Phase 5? | Three. Traffic and the look of the lines are hard to judge from tests |

**Taken as agreed** from the discussion: a base only buys time against a raid, and lines and upgrades stay in a region.
