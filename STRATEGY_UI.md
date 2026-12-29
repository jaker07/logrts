# Strategy mode made clear

Planned 2026-12-26 from the user's playtest, approved the same day. Integration branch `strategy-ui`; in `main` since 2026-12-28 (the user's word).
Points marked **(user)** are the user's decisions; the rest are defaults to be judged in the next playtest.

**Why.** It is unclear what many functions do, large events happen without a chance to answer them, and actions don't explain themselves. In the
playtest an attack ordered on an undefended region was won without a word, and the battle that opened instead was the defense of another one, which the player left
as if it were his attack. A key region was lost that way, with 75 armed vehicles waiting unused at home.

**The rule for all of it: show facts and options, not advice.** The player turned down a list of suggested orders before.

| Task | What | Files it owns | Who |
|---|---|---|---|
| [x] **U1** Response | An attacked side can answer; help arrives late; the computer reckons with it | `src/`, `rules.json`, `campaign/ai.json` | Opus |
| [x] **U2** Dropdowns | Every figure at the top opens its own dropdown; reserves among them | `CampaignScreen.Top.cs`, `.Figures.cs`, new `.Reserves.cs`, `Dropdown` in `Widgets.cs` | Sonnet |
| [x] **U3** Actions explained | Military bar, operation and vehicle windows say what they do; "Speed up construction" | `CampaignScreen.Military.cs` | Sonnet |
| [x] **U4** Economy, research, trade | The bar, a production window, names on icons, Market and Diplomacy untangled | `CampaignScreen.Bar.cs`, `.Economy.cs`, `.Diplomacy.cs`, `.Research.cs`, new `.Production.cs` | Sonnet |
| [x] **U5** Threats and checklist | Threats on the map, "This turn" as a checklist, "Are you sure?" | `CampaignScreen.Checklist.cs`, `TheaterView*.cs` | Sonnet |
| [x] **U6** Turn report | Sections by importance, losses under their battle | `CampaignScreen.Reports.cs` | The orchestrator |
| [x] **U7** The turn told in order | Announcements, the answer to an attack, attack and defense told apart | `CampaignScreen.Turn.cs`, `Hud.Goal.cs` | Opus (the orchestrator) |
| [x] **U8** First-turn guide | A walkthrough that can be skipped, and "?" on each screen | `CampaignScreen.Tour.cs` | The orchestrator |

U1 to U6 run at the same time. U7 needs U1; U8 needs all the others. A task that must touch another's file changes as little as it can and says so in its report.
Shared by all: `descriptions.json`, and `CampaignScreen.cs` only where a window has to be registered.

**Done beforehand:** `CampaignScreen.Turn.cs` split into `.Turn.cs`, `.Checklist.cs` and `.Guide.cs`; `Intro(into, text, width)`, the sentence or two under a window's
heading; `NationView.Threats()`, `Reserves` and `ArmedReserves`, with tests.

**Words, the same everywhere:** *Reserves* (never "the pool") are vehicles at home without a force. *Speed up construction* is the old "Build up".
*Attack* takes a region, *raid* damages it, *defense* is an enemy attack on yours. *Key region*, never "capital".

## U1 An answer to an attack
1. **The turn stops for every enemy attack or raid on the player's land,** also where nobody defends it, before anything is fought. The player can:
   send help, then fight or let the computer decide; do so without help; or **fall back**: the region is given up, its forces retreat to a friendly neighbor without a fight.
2. **Help (user):** reserves, and forces in neighboring friendly regions that haven't moved or fought this turn. It reaches the battle **about 15 minutes after it began**, at the defender's
   entry points. One figure in `rules.json`. Reserves take as long as neighbors, for the surprise is the same. A battle can begin with only what is lent to every headquarters.
   Help that survives stays in the region if it was held, and goes back where it came from if it was lost or never arrived.
3. **Both sides (user):** the computer answers the player's attacks the same way, and the two computers each other's. Local nations don't.
4. **The computer reckons with it (user)** when it chooses when and where to attack: with what it has seen in the target's neighbors, and
   an allowance for reserves, each counted for less because it comes late. The player's own forecast shows the same: odds as things stand, and "if they are reinforced".
5. **Worked out, not played:** late help counts for part of its strength, fitted to played battles as `CAMPAIGN.md` section 10 does.
6. **News of the turn:** `State.News`, cleared when a turn ends and filled in the order things happen: an operation that met nobody, a region won, lost,
   lost undefended, or given up; a raid that got through or was beaten off. Each with nation, region and where from.

What U7 builds on: `CampaignSim.Answers()` (what could be sent, from where, with strength, or why not), `Answer(forces, reserves)`, `FallBack()`, `EndBattle(...)` as now, `State.News`.

## U2 Dropdowns at the top
1. **(user)** Pressing a figure opens a dropdown attached to it, about that figure only. No window in the middle, no tabs. Pressing again, Esc or a click elsewhere closes it; another figure
   opens its own instead. The map stays usable and isn't dimmed.
2. Money, manpower, war support, power fuel and key regions keep what their screens show today. Goods show what is made, what is used, the balance, where it is, and why it is short.
3. Every figure has its name in words, not only an icon.
4. **Reserves** are a figure of their own: the count, what kinds, what the plants finish next turn, and where vehicles come from: your vehicle plants, arms offers on the
   market, allies, captured ones. From there to production, to the market, and to sending them out.

## U3 Actions that explain themselves
1. Every window starts with what the action does, what it costs, when it happens and what it rules out. Figures come from the rules, never typed into the text.
2. **Speed up construction:** what is being built there, turns left now and with it, what it saves, and that it takes the turn's one operation. Unavailable, with the reason, where nothing is being built.
3. **Reinforce and New force** say where the vehicles come from and when they arrive. With no reserves they still open and say how to get some.
4. The military bar's buttons stand in groups by purpose, with a reason on what is unavailable. "Pool" becomes "reserves" in all texts.
5. An attack on a region where nobody was seen says that there may be no battle.

## U4 Economy, research and trade
1. Buttons grouped by purpose. Facilities have names under their icons, and no two kinds share an icon in one row without one.
2. **Production** in a window of its own: each vehicle with its share, cost, what is finished next turn and what holds it up. The bar keeps a summary. Nothing runs off the bar's edge at 1920×1080.
3. Market is trade only. Relations and embargo are in Diplomacy only.
4. Send, Build, Production, Market, Diplomacy, Shortages and the technology tree start with an `Intro`. The two priorities of a facility ("first", "last") are explained where they are set.

## U5 Threats and the checklist
1. **On the map** each region beside the enemy shows own strength against what was seen next door, marked when outnumbered or empty by icon and color. The tooltip says how old and how sure it is, and that more can come this turn.
2. **This turn** lists what is open, each leading to its place: the operation not used, reserves waiting, a research project free, decisions, shortages, threatened regions; ticked when done. It replaces the
   warnings at the top left that say the same. Facts only.
3. **"Are you sure?" (user):** End turn lists the serious things and can always be confirmed: a key region that is empty or outnumbered, decisions unanswered, crews that can't be paid, research idle, lapsing offers. Nothing serious, no question.

## U6 The turn report
Sections with headings, empty ones left out: *Battles and territory*, *Decisions*, *Problems*, *Other news*. Each battle says who attacked where and how it ended, with its losses on both sides under it. A lost region is red and first.
Production, deliveries and the like are one line each kind, in *Other news*.

## U7 The turn told in order
1. After End turn, what happens is announced one after the other, each until the player goes on: "You took Ashfields. Nobody defended it", then "**The enemy attacks Tarn Crossing**".
2. The screen for an enemy attack is red, says **Defense**, and holds the answers of U1; the one for the player's attack is amber and says **Attack**.
3. The battle says all the time which of the two it is and what is at stake, and when help arrives.
4. Retreat says what it costs: "Tarn Crossing falls to the enemy".
5. A lost region always gets an announcement of its own, defended or not.

## U8 The first turn
A few steps, each pointing at the part of the screen it is about: the goal, threats, reserves, ordering an attack, the checklist, End turn. It can be skipped, is shown once, and can be opened again from the menu. Every window has a "?" that explains it in a few sentences.

## After the third playtest (2026-12-27)
Nothing showed that an order waits for the end of the turn, or what it leaves to spend. Now every figure and list about something that can be ordered shows both, in the places that were
there already (`NationView.Ordered.cs`, `CampaignScreen.Ordered.cs`; the rule is in `UI_GUIDE.md`, section 11). Splitting and merging forces happen at once.

## As built (2026-12-26)
- **U1:** `CampaignSim.Answer.cs`. Help can come from regions next door and from the reserves if home can be reached. In a fight that is worked out it counts half,
  in a raid nothing, because most raids are over after 7 to 9 minutes. An attacker counts on half of the strength seen next door and an allowance for reserves. Versions of saves are unchanged.
- **U2:** a single `Dropdown` under the figure pressed; the map stays usable. What the plants finish next turn comes from running the turn on a copy (`NationView`).
- **U3:** the operation window also shows the odds "if they send help". Speeding up construction is refused where nothing is being built or ordered.
- **U4:** the production window can be opened for any place (`ShowProduction`); reserves and the New force window lead there.
- **U5:** the row of reserves opens their dropdown. The question at End turn holds back nothing.
- **U6, U7:** `State.News` is told in windows of its own, and what has been told is remembered, also over a save. An announcement always comes before the battle after it.
- **U8:** the tour is `CampaignScreen.Tour.cs`; that it has been seen is kept in `user://guide.cfg`, not in a save. It hides while a window or dropdown is open.
  The announcements have no "?", for they are one sentence and a button; the menu and the end of the war have none either.
