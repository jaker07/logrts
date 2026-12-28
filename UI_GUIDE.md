# Interface Guide

Status: **In force for the battle layer; binding for the strategic layer when it is built.** This is
the rulebook for everything drawn on the screen over the world or the campaign map. Read it before
adding or changing any interface, in either mode. Art rules (goods colors, map look, audio) are in
[STYLE_GUIDE.md](STYLE_GUIDE.md). Section 11 says what the strategic layer takes over as it is, and
what is still a draft.

The numbers here are the ones in the code. Colors, icons and controls live in `game/scripts/Ui.cs`:
change them there and here together, never in one panel only.

---

## 1. Principles

1. **Pictures before words.** An icon, a bar or a number wherever one will do. Words are for names,
   for questions, and for what a picture can't say. On the strategic screen, where a decision weighs more than speed,
   names and one plain sentence stand beside the pictures (section 11).
2. **Show what can be done now.** Offer only the actions that the mode and the selection allow.
   Everything else is one click away, not on screen.
3. **The world is the main thing.** Panels are small, translucent and at the edges. No frames, title
   bars, gradients, shadows or rounded boxes.
4. **Everything has a fixed place.** A control never moves because something else was selected. A
   panel that changes its content keeps its size.
5. **Never color alone.** Each color comes with an icon, a bar length, a number or a tooltip.
6. **Say why not.** Anything unavailable gives its reason.

## 2. Screen layout

| Place | What goes there | Battle |
|---|---|---|
| Top center | Stocks and time, always visible | Base name, goods, power, clock, outposts left, speed, menu |
| Below it | Warnings, fights off screen and notices, only while they hold | Fuel, ammunition, network, bridges; "Convoy under attack, 140 m south of the headquarters" |
| Top right | What arrives from elsewhere | Supplies from home by entry point |
| Bottom center | **The bar:** modes, the selection, and its actions | Build mode and fight mode |
| Bottom left | **Stock panel** of the selected building of yours, in build mode only | What a base holds and which of its factories have stopped; a factory's inputs and outputs |
| Bottom right | Minimap with the overlay switches on its left | Supply, network, deposits |
| Above the bar | Hints for the tool in hand, and short messages. A hint changes with what is under the mouse when that changes what a click does | "Click a building to demolish it", "Click to destroy this bridge" |
| Center | Windows and questions, over a dimmed world | Company details, demolition, menu, sound, result |
| Left side, above the stock panel | Kept free for the world | |

- Everything has to fit **1920×1080** without overlap, and stay readable at 2560×1440. Sizes are in
  pixels and don't scale.
- 12 px between a panel and the edge of the screen. The top bar touches the edge.
- The bar is **1180 × 176** (`Hud.BarWidth`, `Hud.BarHeight`) whatever it shows. The in-game test
  measures it (`BarFits`); add a check there for any new content.

## 3. The bar

From left to right, separated by thin upright rules:

1. **Mode switch.** Large buttons with icon and name, always in the same place. Tab switches too.
2. **Groups** of the mode (in build mode: base, extraction, materials, arms), as a column of icons.
3. **Main area:** either things to choose from, or the selection with its figures and actions.
4. **Right end:** in build mode, the tools that need no selection (road, pontoon bridge, permanent bridge, route, demolish) in a row
   along the bottom, and above them what goes with the main area: a queue, a recipe, a count. In fight
   mode, the orders and then the company cards. A card shows a small + while the selection could join that
   company, but not while a whole company is selected, so a slip can't merge two.

Rules for modes:

- A mode is a kind of work, not a kind of object. Add a mode only if the player would stay in it.
- A deposit is selected like a building: a ring round it, and its kind and what is left in the bar. Vehicles, buildings and supply
  lines go before it. What the enemy digs out of sight doesn't show until someone looks.
- A planned road is selected the same way: a band along its plan, and in the bar its length left, what it still costs, the engineering
  vehicles on it and a button to cancel it. Vehicles and buildings go before it, and it goes before supply lines and deposits.
- **Bridges.** Both bridge tools aim the same way: pointing at water draws the shortest span over it, and a click orders it; a click on a bank
  picks one end, and the other bank is picked next (right click starts again). The span is green where it can be built and red where not, with its
  water width, price and time, or the reason, in the hint line. A road aimed across water says it needs a bridge and what both cost;
  where there is a way round more than twice as long, the road takes it and the hint adds the length and cost with a new bridge.
- A bridge is selected like a planned road. One on order shows its progress, what was paid, the engineering vehicles on it and a button to call it off
  (Delete), with all goods back; it shows on the map as a faint span that fills. A standing one shows its kind, health, how many vehicles may be on it
  and what mending costs. It comes after planned roads and before supply lines; a second click goes on to the line over it.
- A pontoon is floats and a narrow pale deck, one cell wide, never a truss.
- Selecting something switches to the mode that handles it. Clearing the selection doesn't switch.
- Picking a tool switches to its mode. Switching mode keeps the selection.
- New content goes into an existing part. If it doesn't fit, it needs a group, a tooltip or a window,
  not a larger bar.

**The stock panel** (`Hud.Stock.cs`) stands to the left of the bar, 340 px wide, and grows upward:

- **A base** (headquarters, forward operating base, entry point) lists every good by name with its amount, a bar for how full it is, and
  what its factories add or use a minute. Goods keep their places; one with none is dimmed, one that a factory lacks is red, a full one yellow.
  Above them stand the buildings that have stopped, each with the reason; pressing one selects it.
- **A factory** says in its first line whether it works, and if not, why, **by the name of the good**: "Stopped: no copper". Under it
  each input as has/needs, with what the base holds or why none comes (none there, kept back by a minimum), then what it makes a minute.
- A vehicle plant shows what the base has of the goods vehicles cost; a generator its fuel; a repair depot its steel and parts.
- The same words stand over the building on the map and in the bar: `BuildingsView.Trouble`. Never "missing inputs".

## 4. Color

| Name | Value | Use |
|---|---|---|
| `Ui.Back` | `#0D0E0B`, 68% opaque | Every panel. 86–94% for windows, dropdowns and tooltips |
| White | `#FFFFFF` | Icons, names and figures that matter |
| `Ui.Dim` | White at 60% | Secondary text, key hints, brackets at rest |
| `Ui.Faint` | White at 30% | Unavailable |
| `Ui.Accent` | Amber `#FF9A1F` | Switched on, selected, in progress. Nothing else |
| `Ui.Warn` | Yellow `#FFD466` | Low, full, waiting: will need attention |
| `Ui.Alarm` | Red `#FF6B59` | Empty, broken, under attack, can't pay, destructive button |
| `Ui.Health` | Green `#86D65B` | Health, and "this is being taken care of" |
| Goods | `Ui.GoodColor` | A good's icon and bars. Section 4.3 of the style guide, lightened for dark panels |

- **Team blue and red belong to the map.** They mark who owns something in the world, on the minimap
  and on the campaign map. They are never used for buttons, selection or panels.
- Warning levels are 0 (white), 1 (yellow), 2 (red) everywhere: `LevelColor`.

## 5. Type

- One font: **Bahnschrift**, slightly condensed (stretch 87). It comes with Windows. It is set in the
  theme (`Ui.MakeTheme`), so new panels must sit under a control that has that theme. Text in the world (`Label3D`: names over
  buildings, supply lines and flags) takes no theme: give it `Font = Ui.Font`.
- Sizes: 24 window title, 19–21 name of the selection, 18 main figures, 14–16 text, 13 cost and
  status, 11 key hints.
- Sentence case, no capitals for emphasis, no bold. Names without an article ("Vehicle plant").
- Figures are whole numbers unless the fraction matters. "Used/available" for pairs (3/8), `+17` for a
  rate, `2 × Main battle tank` for a count. Percent for shares.

## 6. Icons

- Solid white silhouettes, drawn for this game as SVG in `game/assets/ui`. Tinted in code, never
  in the file. They must read at 20 px: few, large shapes and gaps of 4 units or more.
- Sheet 64 × 64. Vehicles 96 × 48, seen from the side and facing left.
- Names: `good_<id>`, `unit_<id>`, `bld_<id>`, `cat_<group>`, `mode_<mode>`, `overlay_<name>`, and the
  plain name of an action or thing (`road`, `stop`, `clock`).
- **Each needs an `.import` file** beside it with `importer="keep"`; copy one from another icon. They are drawn at
  run time at exactly the size asked for (`Ui.Icon(id, height)`), which keeps them sharp.
- **New good, vehicle or group: draw its icon with it.** A simulation test fails without one. A
  building without an icon of its own uses the mine or factory icon with its product in the corner.
- One icon, one meaning: the bulldozer demolishes buildings; the rubble icon disbands or removes
  something that isn't a building. Reuse an icon only for the same idea.
- No emoji, icon fonts, photographs, rendered models or icons taken from other games.

## 7. Components

Build from these. Don't style a `Button` or `Panel` by hand when one of them fits.

| Component | Use it for | Rules |
|---|---|---|
| `Ui.Glyph` | An action, tool or switch | Bare icon, no box until hovered. Name, icon, size, tooltip, key. 42 px orders, 24–30 tools, 14–18 small steps |
| `Ui.Slot` | One thing to choose: a building, vehicle, company | Four corner brackets around icon, then bars or cost. Brackets and fill turn amber when chosen |
| `Ui.Button` | An action that needs a word | In windows and questions only |
| `Meter` | A share from 0 to 1 | 2–7 px high, in the color of what it measures, over the same color at 25% |
| `StatRow` | Icon, bar and figure in a row | The figures of a selection |
| `CostRow` | A price | Goods icons with amounts; what can't be paid is red |
| `RecipeRow` | What something makes | Inputs, arrow, outputs, clock, power |
| `Corner` | A number on a slot | Count at the top right, number key at the top left |
| `Ui.Rule` | Between parts of a panel | Thin upright line, white at 22%. Not between items of a kind |
| `Ui.Picture`, `Ui.Text` | Icons and text that aren't pressed | |
| `Pin` | Placing a panel | Anchored to an edge or the center, growing inward |
| `Pane` | Content that follows the selection | Rebuilt only when its key changes; figures update in place |

- **Panels** are a plain translucent rectangle. A white line along the left edge marks the bar, windows
  and questions; a colored line along the bottom marks an alert.
- **Order within a slot:** icon, name if it isn't obvious, then bars or cost. Bars always go health,
  fuel, ammunition (or load, or drones).
- **An empty place** that can be filled is a slot with a plus, dim icon of what belongs there.
- **Lists of places** (where a good is stored) open as a dropdown under what was clicked: icon, name,
  bar, amount, largest first, rows keeping their places while open. Choosing a row goes there and
  closes the list. A list opened from the bar opens over what was pressed (below it has no room);
  Esc, or pressing what opened it again, closes it. The goods of a new convoy route (at the mouse),
  a vehicle's load and the vehicles that can join a convoy are lists of this kind (the `Dropdown` in
  `Widgets.cs`). Each row of a store list ends with a **Keep** figure (minus, number to type, plus; 0 by default): the
  least of that good the place holds back from production. Enter or a click elsewhere ends typing.
- **Versions with another drive** share the slot of the diesel one in a plant's panel; the glyph in its top left corner switches (fuel can, hollow bolt, full bolt).
  Charge has the battery icon and yellow, where fuel would be.
- **Pause** is a toggle glyph (pause icon, amber while on) beside a producing building's other tools. A
  mine without a line says so and has **Make supply line**.
- **The vehicle report** (report icon at the end of the top bar, or U) lists every type the player has: all, on supply lines, in companies, free, being
  built. Pressing a row selects those on the map.
- **A supply line's panel:** name, from → to, status (which names what is waited for, and the type and number of vehicles it lacks), and the word buttons
  **Change destination** (then click a base) and **Delete line** (red; also the Delete key). Beside them
  one column for each vehicle of a convoy: icon, what it takes there, what it brings back (each a slot that
  opens the goods it could carry; a dim plus is nothing; an escort has the fight mark), and a cross that takes it out.
  A plus after the last lists what can haul or escort, each type once. The slot marked **support** after it takes the
  one support vehicle and shows its good, two for a Field Maintenance Vehicle; a full convoy without one has no such slot. In front of the two rows are
  **→** and **←** with the goods that go each way; pressing one lists them with **Wait until full** and a
  **Maximum** each (0 means no limit), and the slot shows a clock and the figure when set. The convoys
  themselves are counted at the right end. A company's line has no rows to choose, buttons or rules.
- **On the ground** a line has its good's color, or a neutral one with the goods' icons halfway along it
  where it carries several.
- **The top bar** shows the total of headquarters and Forward Operating Bases, labeled "All bases", with
  each place (and entry points apart) in the tooltip. With a base, or a building in its reach, selected
  it shows that base's stock under its name.
- **Formations** are four small glyphs in a row under the orders, the current one switched on; only with two vehicles or more. A company with five orders gets those at 28 px in
  three columns, so that the bar keeps its size. While one is drawn on the ground every vehicle has a ring with an arrow the way it will face and a faint line from where it is: white
  for those that fight, light blue for support, filled green where trees hide it. The hint line names formation and spacing.
- **The new company card** (a slot with a plus) makes the selection a company. With nothing selected it opens a window listing the suggested
  company: a row per type with icon, name, "5 free", minus, figure and plus, then Cancel and **Form company** (accent). After that the next click on
  the ground or minimap is where they gather (a hint line says so); Esc or a right click means beside the closest base.
- **A rally point** is a flag among the tools of a building that makes vehicles. A right click on the map with the building selected does the same, and one on
  the building itself removes it. While the building is selected a white flag in a ring marks the place, with a line from the building and, on a
  company's vehicle, "Company 3" over it; the minimap has a small flag. In a battle the flag icon means nothing else.
- **A company vehicle on its way to join** has the arrow in the corner of its company card, amber, and "on its way to join" in the tooltip.
- **A damaged building** shows, beside its health, a wrench and the steel a repair takes ("None" for the headquarters), with
  the reason in the tooltip. While engineers are sent to it, the line under its name says how the repair stands. An engineering
  vehicle shows the steel aboard as "12/20" among its bars.
- **A Vehicle Repair Depot** shows the steel and parts it has ready ("12/60"), a slot for each bay (the vehicle, its health; a dim wrench
  and "Free" when empty; pressing one selects the vehicle), and how many are waiting or on the way. The line under its name says what it is doing or
  waits for. A selected vehicle that is going to one or standing at it says "for repair" with the wrench.
- **A company vehicle that has gone to a support vehicle** says what for, with that good's icon or the wrench: "for fuel", "for ammunition", "for repair",
  and "going back" once it has it. On its company card that is the same icon in the corner, amber, or dim on the way back.
  A support vehicle that has left its place because of an enemy says "keeping out of fire" with the bunker icon, and a robot on its way home for want of network "going back to a base", both amber.
- **A Field Maintenance Vehicle** shows the steel and parts aboard as two bars in their goods' colors ("29/30", "24/25"), in the selection
  and on its company card, and a line saying what it is repairing or waiting for ("Repairing main battle tank", "Going to repair main battle tank", "Waits: main battle tank was just in a fight", "Waits: no base has both
  steel and parts"). In a supply line's convoy: "Empty: refills from the line's next end", "Off to refill", "Going back to its convoy", or "Empty: no
  base has both steel and parts". On a company card that is a wrench, green while working and amber while held up.
  A right click with one selected on a damaged vehicle orders the repair; where that can't be done it stays put and a message says why, as with
  one above 75%.
- **Vehicles a building makes** stand in two rows, as many across as that takes.
- **Electronic warfare:** jammed ground is hatched in the network overlay, in the color of the side whose jammer it is (of the enemy's, only those
  that are known). A located transmitter is a red ring with an icon in it, and a cross on the minimap: the vehicle or building when the fix is exact, two arcs
  and a dot when it is only somewhere in the ring; fainter once it is no longer heard. Two jagged lines mean jammed: over a robot, in the
  selection, on a company card. The mast crossed out is silent mode.
- **A hauling truck** shows its good's icon, name and "14/20" in the bar, and the icon above it while selected.
- **Corner mark:** an object's product or role as a small icon at its top right.

## 8. States and feedback

- **Available, hovered, on, unavailable:** plain; white at 14–16% behind; amber at 28% behind, with a
  line under it (slots: amber brackets); icon at 30%.
- **Unavailable** controls stay visible if the player could make them available, and say why at the top
  of the tooltip. Those that make no sense for the selection are left out.
- **Nothing there** (a good with no stock) is dimmed, not hidden, so that places don't move.
- **Warnings** are an icon and a count under the top bar, shown only while they hold. Pressing one
  selects the units concerned or goes to the place. **Notices** are events in a few words for 10 s.
- **Fights** have a row each: contact is being hit or firing, not seeing. A row shows an icon, what is
  fighting and where ("Tanks under attack, 300 m north of the headquarters"); pressing it or J goes there.
  At most four, one for all that happens within 250 m, hidden while the fight is on screen and gone 20 s
  after it ends. Rows keep their places. The sound plays once for a new fight, not for each hit.
- **Refused orders** give their reason above the bar for 4 s, with the error sound.
- **A factory with no room to grow** (its upgrade waits) shows a warning line under the alerts, with the icon, in
  the warning color; pressing it goes to the factory. It goes when the room is clear.
- **Placing a factory** that can grow shows, in faint blue, the footprint of its highest level at the same corner as
  the building; it never stops the first level being placed.
- **Sounds:** `ui_click` on every press (built in), `ui_confirm` when an order is accepted, `ui_error`
  when refused, `ui_alert` when a warning gets worse. Don't add others for single buttons.
- Nothing blinks, bounces or slides; panels appear and go at once. The one exception is the ring that
  pulses on the minimap where a fight is going on or a notice points.

## 9. Tooltips, questions and windows

- **Every control has a tooltip:** what it does, with its key in brackets: "Build a road (R)". Then the
  figures that aren't on screen, one per line. An icon or figure that isn't obvious has one too.
- **A tooltip never covers its neighbors in a bar.** For anything in a panel pinned to the foot of the screen it stands above the
  whole panel (`Widgets.Pin` sees to it).
- **Questions** come before anything that destroys what the player built. They name the thing with
  its icon, show in goods icons what comes back and what is lost, and mention side effects ("Its
  supply line is removed too"). The figures come from the simulation, not from the interface.
- Buttons are Cancel, then the action by its name ("Demolish", not "Yes") in red with its icon. Enter
  accepts, Esc cancels. Anything that can be undone for free is not asked about.
- **Sound** is a window opened from the menu: a slider (amber fill, white at 22% track, number at the end) each for master,
  music, voices and effects; releasing one plays a sample. Done or Esc goes back to the menu.
- **The enemy's level** is chosen in a window opened by **Base against base** in the menu: Easy, Normal and Hard as
  buttons, each with one line on what it means beside it, and Cancel (Esc) back to the menu. The result screen names the
  level and, under **What the enemy was doing**, lists the enemy's main moves (time, then words) in a list that scrolls,
  with a line on rescues if there were any. Play again keeps the level.
- **A custom battle** is chosen in a window opened by **Custom battle** in the menu: the region in a list, then a row of
  toggle buttons for each other choice (nation, operation, side, both armies, supply, technology, enemy level), what each
  side brings as vehicle icons with counts, and Cancel (Esc) and **Start the battle** (accent). Its result offers Play again,
  Look at the map and Back to the menu.
- **The length of the war** is a row of two toggle buttons in the window that starts a campaign: Normal war, Short war.
- **The battle result** shows units, buildings and goods as icons with counts in rows with a word at the left; the name is in
  each one's tooltip. Damaged survivors are a wrench with their count, roads the road icon with their length.
- **Windows** are for details that need more room than the bar, one at a time, over a dimmed world.
  The battle goes on behind them, so what they show stays current.

## 10. Input

- **Mouse and keys both.** Frequent actions have a key, shown small at the icon's top right and in the
  tooltip. Keys are listed in [README.md](README.md); keep that list complete.
- **Esc** undoes one step: question or window, dropdown, tool, selection, then the menu.
- Controls never take keyboard focus (`FocusMode.None`): the keys belong to the camera and orders.
- Left click selects or presses, right click orders or cancels. The same holds on the minimap.
- With vehicles selected, a right press on open ground waits for the release: a click sends them, a drag places their formation. On an enemy it orders at once.
- A drag that began on the ground stays a drag on the ground, even over a panel. A panel only answers
  presses that began on it.
- Panels stop the mouse; the space around them lets it through (`MouseFilter`).

## 11. The strategic layer

The campaign must feel like the same command post, seen from farther back. It uses the same theme,
colors, font, icons, components, sounds, tooltips, questions and keys, from the same `Ui.cs`.
**Sections 1 and 4 to 10 apply unchanged.** The map itself follows section 16 of the style guide.

What carries over directly:

- A good, power, vehicle or building has **the same icon and color** in both layers.
- **Pausing and speed** give way to the turn: date or turn number, and "End turn", in the same place.
- **Team colors** stay on the map: regions, borders and forces. The selected region is outlined in
  white, not amber or blue; amber stays in the panels.
- A **minimap** isn't needed if the whole theater fits the screen. The overlay switches stay at the
  bottom right either way.

Where things are (the places in section 2 stay):

| Place | Strategic layer |
|---|---|
| Top center | Two rows: menu, money, manpower, war support, fuel burned for power, key regions, reserves, date, turn report; below them the national total of every good. Every figure has its name in words |
| Top left | Only forces short of fuel or ammunition. Everything else that is open stands in *This turn* |
| Top right | Goods arriving under agreements |
| Bottom center | The bar: the three mode buttons with their names, what the chosen place is, then what the mode has there |
| Right, above the bar | **This turn**: a checklist of what is open, what else is ordered, and **End turn**, the largest button on the screen |
| Bottom right | Overlay switches, one above the other: supply, industry, intelligence; front lines and deposits are switches of their own, both on from the start |
| Center | One window at a time: news of the turn, battle, turn report, supplies, send vehicles, build, fallen bridges, production, market, diplomacy, technology tree, forces, operation, fights, menu, end of the war. Never the details of a figure at the top: those open under it |

- **Show facts and options, don't give advice.** The player rejected a list of suggested orders. The screen shows what can be done where it
  can be done: regions that can be attacked carry an "Attack" chip with the odds until an attack is ordered.
- **Deposits** are marked under a region's name with the good's icon: `1/3` is a mine of level 1 on a deposit of size 3, only the size on land of other
  sides, and a green plus where the player can build or raise a mine now. An overlay's own chips go below them.
- **The rail grid:** rails of the player's grid are drawn strongly on a pale bed, all others thin and dim. In economy mode the regions on it carry a rail mark above their name. Regions that
  rail or bridge works would bring onto it are lit in amber while the build window is open there, and while such a work is ordered or under way. The build window names them under the row; its infrastructure group comes first.
- **Fallen bridges:** a region of the player's whose bridges are all down has a broken bridge under its name, in every mode: yellow with "down", amber with "ordered" or the turns left. Pressing it opens
  a window with how the region is supplied now, what rebuilding brings back, price and time, and *Rebuild bridges*. The build window offers the same.
- **Every action explains itself.** A window opens with an `Intro` under its heading: what it does, what it costs, when it happens, what it
  rules out, with figures from the rules. A "?" beside its cross opens a few sentences more (`descriptions.json`, "windows"). What isn't available says why.
- **Splitting and merging forces happen at once,** and a message says what came of it; every other order of a force waits for the end of the turn.
- **The same words everywhere:** *reserves* (never "the pool"), *speed up construction*, *attack*, *raid*, *defense*, *key region*.
- **This turn** has a row each for the operation, threatened regions, reserves, research, decisions, shortages, offers and crew pay. An open one has an icon in
  its color and leads to its place; a settled one is ticked and dim. It grows upward, so End turn never moves. The button says what ending the turn leads to: "End turn",
  "End turn and fight", or "End turn and attack" where nobody was seen and there may be no battle. The cross calls the operation off.
- **Threats:** a region beside the enemy shows its own strength against ≈ what was seen next door. Outnumbered has a warning sign and a yellow edge, empty a cross and a red one.
- **What happens is told in order.** After End turn each large event has a window of its own with *Continue* (Enter), before the next battle or the turn report. A region
  that was lost always has one, defended or not.
- **The battle window** opens where the turn stops. A band at its head says which kind of battle it is: amber for the player's own attack or raid, red for a
  **defense**. Then who fights, what wins it and what is lost with it. It can't be closed; Esc opens the menu, and it comes back after that.
- **An enemy attack can be answered** there: a row for each force next door and one for the reserves, pressed to send them, with the chance to hold before and
  after and when they arrive. Then *Fight the battle* (accent), *Let the computer decide it* or *Fall back*, which asks first.
- **The game opens with the campaign saved last,** or with the choice of a new one (`StartScreen.cs`) when there is none, it is over, or it can't be read; the last two
  are said above the choice. A battle saved halfway opens paused. It never opens on the practice map; *Single battles* leads to the battle menu. Outside the campaign the panel at the top left says what the battle is about, also that
  practice has no enemy.
- **In a campaign's battle** a panel at the top left holds the goal, the time left (yellow under 15 minutes, red under 5) and
  Retreat, which asks first and says what it costs ("Tarn Crossing falls to the enemy"). In a defense its edge and title are red, and it says what is at stake and counts down
  to help on its way. In a raid it counts the raid targets; the bases that count are labeled "raid target", the others "not a raid target", and lost ones that don't count get a dim line of their own. The battle's menu offers nothing that would leave the campaign, and the result leads back to it.
- **The first turn** has a tour: seven steps in a small panel beside the part of the screen each is about, framed in amber. It blocks nothing, can be skipped, comes by itself only
  once, and is in the menu as *Show me around*. *How the war is played* is there too.
- **The bar by mode.** Buttons stand in groups under small headings. The campaign starts in *Military*: the operation of the turn, forces and reserves (with *Send vehicles*), reports, then the
  chosen force's orders and the forces as cards. *Economy:* this place (Build, Production), trade and nations (Market, Diplomacy), goods (Supplies); the place's stock; its
  facilities as slots with their names (press to change who is served first); what its plants finish next turn. *Research:* the two projects. For a region that
  isn't on the player's side it says in words whether it can be attacked, from where, and with what chance. Nothing runs off the bar at 1920×1080.
- **Production** is a window: a row for each vehicle by plant, with share, cost, next turn, reserves and what holds it up. **Market** is trade only; relations and embargoes are in Diplomacy.
- **What the player built in a region's battles** is a row in its heading: up to three building icons with counts, the rest as "+4", and the length of
  road. Yellow means a building under half health, or a bridge down. The tooltip lists everything.
- **Orders wait for the end of the turn.** What is waiting is shown where it was ordered and can be taken back there; on the
  map, moves and the operation are arrows. A new order for the same thing replaces the old one.
- **A figure is what is left, and what is ordered stands after it in amber:** `4,300  –700  +500` is 4,300 left, 700 ordered away, 500 coming when the turn ends. This holds for
  money, manpower, reserves and goods at the top, the stock in the bar, and the Market and Send windows (`Left` in `CampaignScreen.Ordered.cs`). The dropdowns list the orders behind
  it, each taken back by pressing it. What orders bring in isn't counted as left to spend. An order that the others leave too little for is refused, with what is left.
- **Amber is the color of what is ordered** in rows and cards too: "level 1 → 2" in Build, "+3" on a force that is being reinforced, "attacks Ashfields" on one that takes part, a card for vehicles on
  their way, a facility's new priority. What is being ended or given up says so and can be kept by pressing it. *Also ordered* in This turn counts every kind of order; its tooltip names each.
- **Selecting a region** keeps the mode and shows that region, but one that isn't on the player's side switches to Military; home is the button in the region's heading.
- **Attacking:** right-click the region, or press Attack and then one of the lit regions. The window says the odds in words and
  what would better them, warns before a neutral nation is attacked, and ends in two buttons: "Order it and keep planning" and "End turn and fight".
- **A right click with a force chosen** sends it to that friendly region, as in a battle.
- **Forces on the map** show strength on both sides (≈ for the enemy's), so that they can be compared.
- **Moving a force** lights the regions it can reach; a left click sends it, right click or Esc leaves it.
- **Clicking a figure** at the top opens a dropdown attached to it, about that figure only: no tabs, no dimmed map. A second press, Esc or a click elsewhere closes it, and another
  figure opens its own instead. Money, manpower, war support and power fuel show bars for what adds (green, "+") and what takes (red, "–"), the balance, and a line of past turns; key
  regions who holds each and for how long; goods what is made and used, where they are and why they are short; reserves what waits, what comes next turn and where vehicles come from.
  Never color alone: every bar has its group's heading and a signed figure.
- **The turn report** opens after each turn, in sections by importance: battles and territory (a lost region first and red, a battle's losses under it), decisions,
  problems, other news. Rows lead to their place or window.
- **Supplies** is one window about the turn to come, with the waiting orders. Each short good comes first: what is made and needed, the stock, and its six uses in the order they are served, with
  what each asks and gets, arrows to move one up or down, and *Usual order*. Every other good has one line. Below stands what went short last turn at places off the rail grid.
- **How a place is supplied** is said under its levels: *On the rail grid*, *By road: up to 1,000 a turn, one turn on the way*, or *Cut off* with the reason.
- **A work says** where its goods come from, when it is finished, what it waits for and who has that instead. *First* and *Last* mark it among the works.
- **The technology tree** is one window: a row for each branch, a column for each tier, lines for what needs what. Effects in
  tooltips are written from the figures.
- **End turn** asks "Are you sure?" when something serious is open: a key region empty or outnumbered, unanswered decisions, crews that can't be paid, research standing idle, lapsing
  offers. It can always be confirmed. Nothing serious, no question.
- Code: `game/scripts/campaign/`, built on `Widgets.cs`, which battles use too. The screen reads `NationView` and changes the
  campaign only by orders, and builds what it shows again after any change.
- Not done: the tree has no illustrations of its own, and the top bar doesn't carry over into a battle.
- **Diplomacy** (the button beside Market, or *Diplomacy* on another nation's region): the other countries listed at the left with relations and standing; at the right the relations meter with the treaty levels marked, what moved relations (by cause, by turn), the three treaties with what each gives and needs, gift buttons, deals and gifts past, and embargo. An order that waits shows *Take back*; a refusal is written under its control in one sentence.

## 12. Adding something: checklist

1. Which mode and which part of the screen does it belong to? Does it need a place at all, or only a
   tooltip or a selection?
2. Is it made of the components in section 7, in the colors of section 4?
3. Does every new thing have an icon, with its `.import` file?
4. Do all controls have tooltips, with key and reason when unavailable?
5. Does it fit at 1920×1080 with the longest names and the most entries?
6. Does it stay in place while its figures change, and stay correct while the battle goes on?
7. Is there an in-game test that presses it (controls have names for that), and a screenshot looked at?
8. Are `README.md` (keys) and this guide up to date?

## 13. Known gaps

Parts that don't follow this guide yet. Fix them when working nearby; don't copy them.

None known.
