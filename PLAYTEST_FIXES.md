# Fixes and additions after the Phase 5 playtest

Planned 2026-12-24 from the user's notes. Built on the branch `phase-5`; in `main` since 2026-12-26, with the user's approval after their playtest. The user decided the points marked **(user)**;
the rest are defaults to be judged in the next playtest. A task is ticked once it is checked and merged.

| Task | What | Who |
|---|---|---|
| [x] **P1** Small fixes | Campaign build window: tooltips, grouped by type. Goods shown rounded down. Vehicles of deleted lines freed | Haiku |
| [x] **P2** Research labs and charts | Research Lab facility; the top bar's figures open screens of sources and sinks | Sonnet |
| [x] **P3** Diplomacy | A screen for each country, gifts, treaties, alliances, for both sides | Sonnet |
| [x] **P4** Rotation and deposits | R turns a building being placed; deposits unknown until explored, for both sides | Sonnet |
| [x] **P5** Suggested company | The company button with nothing selected suggests one | Sonnet |
| [x] **P6** Movement | Companies that don't react; support vehicles keep out of fire; robots without command come back | Opus (the orchestrator) |
| [x] **P7** Formations | Road column, defensive line and attack wedge, placed by dragging | Opus (the orchestrator) |

All six run at the same time, each on its own branch. The save versions (battle 31, campaign 7) were raised once for all of them.

## P1 Small fixes
1. **Build window** (`CampaignScreen.Economy.cs`, `BuildContent`): every row has a tooltip that says what the facility does, in one or two plain
   sentences (`descriptions.json`; roads, rail, ports and fortifications too). Rows stand under headings by type, with the same types, names, order
   and icons as the battle's build palette; roads, rail, port and fortification under "Infrastructure".
2. **Goods in battle** are shown rounded down, everywhere a stock is shown against a price, so that "8" means 8 can be paid. Seen as: 7.6 electronics
   read "8", and a tank for 8 was refused. A price is payable the moment the stock reaches it, small rounding errors aside.
3. **A deleted supply line frees its vehicles** wherever they are: standing at an entry point or a mine too, they count as free, a new line takes
   them, loaded or not, and otherwise they come home to the nearest base.

**As built:** as planned. A vehicle on its way home obeys any order and stops there; a company's vehicles stay with the company. Cargo trucks wait inside
the base, all others stand beside it with their load in its stock.

## P2 Research labs and charts
1. **Research Lab:** a facility of the strategic layer only, never offered or placed in battles, like ports and fortifications. **(user)** One in each region
   held, no levels; each adds 10 % of the home research points. Damage lowers it, and it is lost or taken with the region. The computer builds them too.
2. **Charts:** pressing money, manpower, war support, power fuel or key regions in the top bar opens a screen for it: what adds to it and what takes from
   it, as labelled bars with figures, the balance, and a line of how it stood in past turns. Figures come from the simulation, which records them each
   turn; money, for instance: home economy, taxes by region, sales, crew pay, purchases, gifts. Key regions: who holds each, since when, what is missing to win.

**As built:** a lab costs 800 steel, 400 parts and 200 electronics over 4 turns, and none is built at home. In battles it has no building: it suffers as
the region's facilities do on average. Every change of money, manpower and war support goes through one method each with its cause (`CampaignSim.Ledger.cs`), kept for 30 turns.

## P3 Diplomacy
1. **A screen for each country,** from a button in the campaign and from a region of that country: relations and what moves them (each cause with its
   figure: deliveries, gifts, broken agreements, embargoes, attacks, events), trade deals now and past, treaties, what each next step needs.
2. **Gifts (user):** money or goods improve relations, less for each further gift within a few turns.
3. **Treaties (user),** in this order, each with a level of relations it needs: trade treaty (better prices both ways), right of passage (forces and goods cross their
   land), alliance. An ally sends vehicles for the pool every few turns; it stays out of the war unless the enemy attacks it. Falling well below the level, an
   embargo or an attack ends them.
4. **Both major nations (user)** use all of this. A country allied to one can't sign with the other.

**As built:** the figures are in `campaign/rules.json` and described in `CAMPAIGN.md`: trade treaty at 25 relations, right of passage at 50, alliance at 75; a gift worth
100 warms relations by one, at most 10 a turn. An ally sends vehicles every 4 turns, and its land can be attacked from. The computer spares only its allies: it may still
attack a country it has a trade or passage treaty with. When it spared those too, too many wars ran past turn 60.

## P4 Rotation and deposits
1. **R while placing a building** turns its footprint by 90°, any number of times; the outline, the largest size of a factory, the model, the entrance and
   the direction it grows turn with it. Otherwise R stays the road tool. It holds for the next building until changed, and in saves and campaign regions.
2. **Deposits** are known only once their ground has been explored: not on the terrain, the minimap, in tooltips or by the reason a mine can't be placed.
   Known ones stay known. **(user)** The computer follows the same rule, and scouts for what it needs. If its economy suffers clearly
   in the duels and can't be mended simply, it keeps knowing them, and this says so.

**As built:** as planned, and the computer explores too: while it lacks a good without a known deposit for it, it sends one scout at a time over ground it has never seen,
its own side of the map first. An unknown deposit looks like the ground round it.

## P5 Suggested company
1. The **+** card with nothing selected opens a list of a standard company taken from vehicles that are free: by default 4 tanks, 3 armed robots, 2 recon
   vehicles, a command post, a tanker, a supply truck, a Field Maintenance Vehicle, or fewer when there aren't as many, with the number free beside each.
   Plus and minus change every type, within the limits of a company.
2. **Form company**, then **(user)** a click on the ground or minimap where they gather. Esc or a right click takes open ground beside the closest base.
   The nearest free vehicles are taken. With vehicles selected the card works as before.

**As built:** as planned. Missing tanks are made up from other armed vehicles; supports are only suggested with enough armed vehicles to go with (figures in
`rules.json`).

## P6 Movement
1. **Companies that don't react** to a move order: find the cause with a test, then fix it.
2. **Support vehicles under fire** (or with an attacker close) leave the line of fire by themselves: behind their company's armed vehicles as seen from the attacker, out
   of its reach where possible, and no farther from the company than needed. They come back when it is quiet. A direct order goes first. Both sides.
3. **Robots without command (user):** after standing for 30 seconds out of the network and out of a fight, they drive to the nearest base (headquarters or forward operating
   base). They finish a move they were given first, and take orders again as soon as they are linked.

**As built:** companies stood still for two reasons.
- Those ahead stopped dead until the last had closed up, so one vehicle with a longer way or stuck held all of them. Now they set off at once, at no less than
  40% speed, and don't wait for one that is stuck, dry or far behind.
- An order to a place without a way there was dropped without a word. Now they go as near as they can, and the player is told.
- Vehicles serving a company's own supply line still don't take its orders, by design.
- Support vehicles come back after 8 quiet seconds, if no enemy was seen near their place in the last minute.

## P7 Formations
Asked for 2026-12-24 with a prompt written for another game; the user approved this version of it.
1. **Three formations** beside today's block, which stays the default:
   - **Road column:** two abreast at most, scouts leading, support in the rear half, a combat vehicle last.
   - **Defensive line:** wide, staggered, the ends a little forward, vehicles in woods where there are some close by.
   - **Attack wedge:** heaviest armor at the tip, scouts at the ends.
   In line and wedge the drone launchers stand behind the front, then command post and jammer, then tankers, supply, repair and the rest; never on the flanks.
2. **Right-drag** (or **F**, then left-drag for an attack): the press is the middle, the direction is where they face, the length how far apart they stand. Markers show
   every vehicle's place. **V**, the wheel while dragging, or the buttons beside the orders change the formation.
3. **A company keeps its formation** until it is given another. On the way, line and wedge hold their shape where there is room and close up where there isn't.
4. A short click moves a company that is drawn up without rearranging it. Several companies chosen together draw up side by side.
5. Left out: scattering and spacing against area damage (every weapon hits one target), a separate way to turn a group (a drag does it).

**As built:** as planned. The rules are in `BattleSim.Shapes.cs`, the drag in `PlayerInput.Formations.cs`. Vehicles in no company take up a new formation with their next
order, so that a button can't call them together from all over the map. Battle saves of version 31 still load.

## Tested together (2026-12-24)
- 453 of 453 headless tests; all seven in-game sections, with pictures of the new screens looked at.
- `bench`: 1.78 and 2.17 ms on average (1.74 and 2.27 before). `duel --check=3` holds.
- `campaigns --check`: all limits hold, for the first time also "Hard beats Easy" (305 of 400; 275 before).
- Open duel checks: 4 at 5 of 8, 5 at 2 of 16 headquarters (5 before; the first assault is on time), 6 at 2 and 2 of 16.
- Finding its deposits hardly costs the computer: 131 vehicles built a battle, 136 with all of them known.
- Saves of older versions don't load (battle 31, campaign 7).

**The computer's formations** (asked for on 2026-12-24, before the playtest): it uses all four, at every level; which for what is in
`AI_OPPONENT.md`, section 9. Its groups draw up as one body instead of company by company.

**With formations (P7), before the computer used them:**
- 459 of 459 headless tests; all seven in-game sections, with pictures of the markers and the buttons looked at.
- `bench`: 1.75 and 2.10 ms on average. Working out the places while dragging takes 0.04 to 0.15 ms for 30 vehicles, at most 9 ms for 200.
- The computer plays exactly as before: `duel --check=3`, 4, 5 and 6 give the same figures line for line, so the open duel checks are unchanged. `campaigns --check` was not run again.

**With the computer using them:**
- 463 of 463 headless tests; the in-game sections combat, operation and companies.
- `bench`: 1.73 and 2.12 ms on average. `duel --check=3` holds, and so do all limits of `campaigns --check` (campaigns work their battles out without playing them, so formations don't change them).
- Open duel checks: 4 at 5 of 8 (5 before), 5 at 3 of 16 headquarters (2 before), 6 at 0 and 2 of 16 (2 and 2 before).
- Raids over the same 16 battles: 315 (293 before), 195 of them got there (172), 104 trucks destroyed (96), 380 vehicles lost (366).
