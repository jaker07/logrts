# LogRTS

A single-player, modern-military strategy game for Windows: real-time battles inside a turn-based strategic campaign, focused on supply, production, and logistics. Built with Godot 4.8 (C#).

Status: Phase 3, building the sandbox slice (see [PHASE3.md](PHASE3.md)): vehicles now burn fuel and refuel near the headquarters and depots. See [DESIGN.md](DESIGN.md) for the overall design and development plan, [CAMPAIGN.md](CAMPAIGN.md) for the turn-based strategic layer, [UNITS.md](UNITS.md) for units and near-future warfare, [AI_OPPONENT.md](AI_OPPONENT.md) for the AI opponent being built, [STYLE_GUIDE.md](STYLE_GUIDE.md) for art and audio direction, and [UI_GUIDE.md](UI_GUIDE.md) for the interface.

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
| Left click or drag, right click, X | Select; move, or attack an enemy; stop |
| F, then left click | Attack-move: stop to fight whatever comes into range |
| Space, `[` and `]` | Pause (orders still work), slower and faster |
| Tab, or click Build or Fight | Switch the bar between build mode and fight mode; selecting something switches it too |
| Click or drag on the minimap | Move the camera; right-click there to send the selected units |
| R, C | Build a road, create a convoy route |
| Delete | Demolish the selected building, after a question that shows what you get back |
| Click a material in the top bar | List the buildings that hold it; click one to go there |
| L | Supply view: depot ranges, convoy routes and shortages |
| J | Jump to the latest attack alert |
| N | Network view: control network coverage |
| G | Drone strike with the selected launch vehicles |
| Ctrl+1 to Ctrl+0 | Make the selection a company |
| 1 to 0, or click its card | Select a company; the list button beside the cards opens its details |
| Right-click a site or planned road | With engineering vehicles selected: work on it |
| F, then click a bridge | Shoot the bridge down |
| Right-click a damaged bridge | With engineering vehicles selected: repair it (costs steel) |
| F5, F9, F3 | Save, load, performance display |
| F4 | Look into the computer opponent: what it wants and why, what it has seen (again: the next one, then off) |
| Esc | Cancel the current tool, or open the menu; closes the Sound window or the choice of enemy level back to the menu |

**Sound** (in the menu) sets master, music, voices and effects volume separately. Releasing a slider plays a sample, and
the settings are kept between runs. The music is turned down by 9 dB while a voice speaks.

**Base against base** (in the menu) gives the enemy a headquarters, forces, goods and supplies like yours on an
even map. Destroy theirs without losing yours. So far the enemy builds its base, hauls its goods and expands, scouts, keeps its vehicles in groups,
defends itself, raids your depots, mines and convoy roads, and attacks with supplied assaults, sometimes after a
feint from another direction. Choosing it in the menu asks how strong the enemy should be: **Easy**, **Normal** or
**Hard** (which starts with 25% more goods and gets 25% more from home). The result screen says which level it was and
lists what the enemy did, minute by minute, under **What the enemy was doing**; **Play again** keeps the level.

The **Skirmish** (in the menu) is a combat test against a few scripted enemies and an outpost. End any battle early
from the menu. Each finished battle writes a result file to `%APPDATA%\Godot\app_userdata\LogRTS\results\`.

## Campaign

The turn-based war: choose **Campaign** in the battle menu, then a nation and a level, or run `.\run.ps1 --campaign`
(`--seed=N` for another one). Each turn is two weeks. Give your orders, then end the turn.

| Input | What it does |
|---|---|
| Left click on the map | Choose a region: the bar at the bottom shows it |
| Wheel, middle drag | Zoom and move the map |
| Tab | Next mode of the bar: economy, research, military |
| Enter | End the turn (it asks first if something would be lost); confirm a question |
| Esc | Close what is open, or leave a move; otherwise the menu |
| F5, F9 | Save and load the campaign. An autosave is also written after each turn |
| Right click while moving a force | Leave it |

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
| `dotnet run --project src/LogRts.SimTests -c Release -- campaigns` | Whole campaigns between two computer players (`--seeds=1-8 --turns=80 --a=hard --b=easy --log=FOLDER`); `--check` holds 32 of them to the limits in PHASE4.md |
| `dotnet run --project src/LogRts.SimTests -c Release -- campaigns --clash` | Clashes in the real battle that auto-resolve is fitted to (`--seeds=1-16`) |
| `.\run.ps1 --inputtest` | Plays through the controls with real input events |
| `.\run.ps1 --inputtest --only=combat+companies` | Only those sections: controls, base, combat, operation, engineers, companies, campaign |
| `.\run.ps1 --setup=stress_1000 --bench=30` | 1,000-unit benchmark with graphics |
| `.\run.ps1 --showroom` | Art and sound review: gray boxes beside generated models, and a sound board |

More launch options are listed in `game/scripts/Automation.cs`.
