# LogRTS

A single-player, modern-military strategy game for Windows: real-time battles inside a turn-based strategic campaign, focused on supply, production, and logistics. Built with Godot 4.8 (C#).

Status: Phase 5 is built (see [PHASE5.md](PHASE5.md)) and the strategic screen has been reworked after its playtest (see [STRATEGY_UI.md](STRATEGY_UI.md)): a campaign can be played from start to finish, with your own battles fought in real time and what happens in them counting on the map. See [DESIGN.md](DESIGN.md) for the overall design and development plan, [CAMPAIGN.md](CAMPAIGN.md) for the turn-based strategic layer, [UNITS.md](UNITS.md) for units and near-future warfare, [AI_OPPONENT.md](AI_OPPONENT.md) for the AI opponent, [STYLE_GUIDE.md](STYLE_GUIDE.md) for art and audio direction, and [UI_GUIDE.md](UI_GUIDE.md) for the interface.

## Running it

Needs the .NET 10 SDK, and Godot 4.8 (.NET edition) unpacked to `..\tools\godot-4.8\` next to this folder (`nuget.config` and `run.ps1` point there).

```powershell
.\run.ps1
```

## Controls

| Input | Action |
|---|---|
| WASD or arrows, Shift + middle mouse drag | Move the camera |
| Middle mouse drag | Rotate and tilt the camera |
| Q / E, mouse wheel | Rotate, zoom |
| Right-drag, or F then left-drag | Place the selected vehicles in formation: the press is the middle, the direction is where they face, and farther is wider. The mouse wheel or V changes the formation meanwhile, Esc calls it off |
| V, or the four buttons under the orders | Next formation: block, road column, defensive line, attack wedge |
| Left click or drag, right click, X | Select; move, or attack an enemy; stop |
| F (or the attack button), then left click | On the ground: drive there, stopping to fight whatever comes into range. On an enemy or a bridge: destroy it |
| Space, `[` and `]` | Pause (orders still work), slower and faster |
| Tab, or click Build or Fight | Switch the bar between build mode and fight mode; selecting something switches it too |
| Click or drag on the minimap | Move the camera; right-click there to send the selected units, or to set the selected building's rally point |
| R, C | Build a road (while placing a building: turn it), create a convoy route |
| Delete | Demolish the selected building, after a question that shows what you get back; delete the selected supply line, or call off the selected planned road or bridge on order |
| Click a material in the top bar | List the buildings that hold it; click one to go there |
| Campaign: the marks under a region's name | Deposits: 1/3 is a mine of level 1 on a deposit of size 3, and a green plus is where you can build or raise a mine. The deposit button at the lower right hides them |
| Campaign: click a figure in the top bar | What adds to it and takes from it, and past turns |
| U, or the report button in the top bar | All your vehicles: how many of each type, on supply lines, in companies, free and being built; click a row to select them |
| L | Supply view: base ranges, convoy routes and shortages |
| J, or click a fight's row | Go to the next fight that is off screen; J also goes to the latest notice |
| N | Network view: control network coverage, and where it is jammed (hatched) |
| M | Silent mode for the selected jammers and command posts, and off again |
| G | Drone strike with the selected launch vehicles |
| Ctrl+1 to Ctrl+0 | Make the selection a company |
| Shift+1 to Shift+0, or the + on its card | Add the selection to a company, which it drives to by itself; the list with a minus beside the orders takes the selection out |
| 1 to 0, or click its card | Select a company; the list button beside the cards opens its details |
| The card with a plus, nothing selected | A suggested company from the free vehicles; after **Form company**, click where they gather (Esc or right-click: beside the closest base) |
| Right-click with a building selected that makes vehicles | Set its rally point, also on the minimap: new vehicles drive there. On one of your vehicles they follow it and join its company; on the building itself the rally point is removed. The flag beside the building's name does the same |
| Right-click a site or planned road | With engineering vehicles selected: work on it |
| Right-click a damaged building | With engineering vehicles selected: repair it (costs steel; not the headquarters) |
| Right-click a Vehicle Repair Depot | With damaged vehicles selected: repair them there (costs steel and parts) |
| Right-click a damaged vehicle | With a Field Maintenance Vehicle selected: repair it, up to 75% (costs the steel and parts it carries) |
| Click a planned road | Its length, cost and engineering vehicles, and a button to cancel it |
| Click a deposit | What it is, how much is left in it (as last seen, if out of sight) and whether a base reaches it. A mine shows what is left under it |
| F, then click a bridge | Shoot the bridge down, also on the minimap. A red ring marks it before you click; a plain right click only drives onto it |
| Right-click a damaged bridge | With engineering vehicles selected: repair it (costs steel) |
| F5, F9, F3 | Save, load, performance display |
| F4 | Look into the computer opponent: what it wants and why, what it has seen (again: the next one, then off) |
| Esc | Cancel the current tool, or open the menu; closes the Sound window, the choice of enemy level or the custom battle window back to the menu |

The game opens with your campaign as it was last saved (F5 or the autosave, whichever is newer; a battle saved halfway opens paused), or
with the choice of a new campaign when there is none to go on with. **Single battles**, there and in the campaign's menu, leads to the battle menu, over
a **practice** map without an enemy, for building and trying the controls. **Custom battle** and **Base against base** are the ones with an opponent.

**Sound** (in the menu) sets master, music, voices and effects volume separately. Releasing a slider plays a sample, and
the settings are kept between runs. The music is turned down by 9 dB while a voice speaks.

**Base against base** (in the menu) gives the enemy a headquarters, forces, goods and supplies like yours on an
even map. Destroy theirs without losing yours. So far the enemy builds its base, hauls its goods and expands, scouts, keeps its vehicles in groups,
defends itself, raids your forward operating bases, mines and convoy roads, and attacks with supplied assaults, sometimes after a
feint from another direction. Choosing it in the menu asks how strong the enemy should be: **Easy**, **Normal** or
**Hard** (which starts with 25% more goods and gets 25% more from home). The result screen says which level it was and
lists what the enemy did, minute by minute, under **What the enemy was doing**; **Play again** keeps the level.

**Custom battle** (in the menu) is one battle of the campaign on its own. Choose the region, your nation, an offensive or a raid,
whether you attack or defend, the size of both armies (small, medium, large), supply (poor, normal, rich), technology (none, the
first tier, all) and the enemy's level. The window shows what each side brings; a raid takes only part of each army, as in the
campaign. The result screen offers **Play again** and **Back to the menu**.

The **Skirmish** (in the menu) is a combat test against a few scripted enemies and an outpost. End any battle early
from the menu. Each finished battle writes a result file to `%APPDATA%\Godot\app_userdata\LogRTS\results\`.

## Campaign

The turn-based war: choose **Campaign** in the battle menu, then a nation, the war's length and a level, or run `.\run.ps1 --campaign`
(`--seed=N` for another one). Each turn is two weeks. Give your orders, then end the turn. In a **short war** the key
regions are held for 4 turns instead of 8, and an armistice comes after turn 30 instead of 80.

| Input | What it does |
|---|---|
| Left click on the map | Choose a region: the bar at the bottom shows it |
| Wheel, middle drag | Zoom and move the map |
| Right click on the map | On a region that isn't yours: attack it from the region next to it. On one of yours: send the chosen force there |
| Tab | Next mode of the bar: military, economy, research |
| Enter | End the turn (it asks first if something would be lost); confirm a question |
| Esc | Close what is open, or leave a move; otherwise the menu |
| F5, F9 | Save and load the campaign. An autosave is also written after each turn |
| Right click while choosing where to move or attack | Leave it |

**Battles.** Enemy regions you can attack are marked **Attack** on the map, with the odds the computer would give it. Right-click one,
then **End turn and fight**, or order it and keep planning. The panel at the bottom right always says what this turn holds and
ends it. The turn then stops at the battle: **Fight the battle** opens it in real time with the forces you sent, and what
comes of it counts in the campaign; or leave it to the computer. The turn stops the same way for every attack or raid on your land: send help
from your reserves or the regions next door (it arrives 15 minutes into the battle), fight, leave it to the computer, or fall back. Small clashes are always worked out by the computer. In a battle, the panel at the top left says
what wins it, how long is left, and lets you retreat; F5 and F9 save and load the campaign, battle and all.

**Finding your way.** Press any figure or good at the top for its details. *This turn*, at the lower right, lists what is still open. The "?" in a window explains it.
The first campaign starts with a short tour; **Show me around** in the menu (Esc) plays it again, and **How the war is played** explains the rest.

The figures and goods at the top are yours; press a good to see where it is. The switches at the bottom right put supply,
resources, industry, intelligence and the front lines on the map. **Shortages** in the economy bar says what went short and why.

`campaigns --log` (under Tests) writes down a whole war between two computers, with their reasons. Its figures are in `game/data/campaign/`: `rules.json`, `nations.json`,
`theater.json`, `market.json`, `events.json` and `ai.json`.

## Layout

| Path | Contents |
|---|---|
| `src/LogRts.Sim` | The battle simulation: plain C#, no Godot, runs headless |
| `src/LogRts.Campaign` | The strategic simulation: plain C#, no Godot ([PHASE4.md](PHASE4.md)). The battle simulation knows nothing of it |
| `src/LogRts.SimTests` | Simulation tests and the headless benchmark |
| `game` | The Godot project: views, input, and interface |
| `game/data` | Goods, recipes, buildings, units, tech, rules, battle setups, art and sound lists; `campaign/` for the strategic layer |
| `tools/assets` | [Asset pipeline](tools/assets/README.md): Tripo generation and Blender cleanup |

## Testing

| Command | What it does |
|---|---|
| `dotnet run --project src/LogRts.SimTests` | Simulation tests (`-- --times` also lists the slowest) |
| `dotnet run --project src/LogRts.SimTests -- bench` | 1,000-unit simulation benchmark without graphics |
| `dotnet run --project src/LogRts.SimTests -c Release -- duel` | Whole battles between two computer opponents, with figures (`--seeds=1-8 --minutes=90 --a= --b= --openings= --log=FOLDER --raids --check=4`) |
| `dotnet run --project src/LogRts.SimTests -c Release -- campaigns` | Whole campaigns between two computer players (`--seeds=1-8 --turns=80 --a=hard --b=easy --log=FOLDER`); `--check` holds 800 of them to the limits in PHASE4.md, in about a minute, and `--even` with it leaves out hard against easy |
| `dotnet run --project src/LogRts.SimTests -c Release -- campaigns --clash` | Clashes in the real battle that auto-resolve is fitted to (`--seeds=1-16`) |
| `dotnet run --project src/LogRts.SimTests -c Release -- campaigns --battles` | The battles a campaign leads to, between two computer commanders (`--seeds=1-12 --turn=1 --stop=50`) |
| `.\run.ps1 --inputtest` | Plays through the controls with real input events |
| `.\run.ps1 --inputtest --only=combat+companies` | Only those sections: controls, base, combat, operation, engineers, companies, campaign |
| `.\run.ps1 --setup=stress_1000 --bench=30` | 1,000-unit benchmark with graphics |
| `.\run.ps1 --showroom` | Art and sound review: gray boxes beside generated models, and a sound board |

More launch options are listed in `game/scripts/Automation.cs`.
