# LogRTS: notes for Claude

Single-player near-future military strategy game for Windows: real-time 3D battles inside a
turn-based strategic campaign, with logistics, production, and energy at the center.
Built for one player on one PC; no multiplayer, no Mac/Linux.

## Design docs (read the relevant one before changing behavior)

- `DESIGN.md`: overall structure, battle layer, economy and energy, phases, risks
- `CAMPAIGN.md`: turn-based strategic layer
- `UNITS.md`: units, control network, electronic warfare, cyber, drones
- `AI_OPPONENT.md`: the AI opponent in real-time battles: rules, code structure, figures
- `AI_TASKS.md`: its build tasks (finished, a record) and the open duel checks
- `PHASE5.md`: the campaign and its battles joined: tasks, decisions and what was built (finished, in `main`)
- `STRATEGY_UI.md`: the overhaul of the strategic screen after the second playtest: tasks, decisions and what was built (finished, waits for its playtest)
- `PLAYTEST_FIXES.md`: fixes and additions after the Phase 5 playtest: tasks, decisions and figures (finished, in `main`)
- `CROSSINGS_AND_RAIL.md`: plan for river crossings (three bridges, fords, pontoons) and the rail grid with one shared stock (being built on branches `crossings` and `rail-grid`)
- `LINES_AND_BASES.md`: plan for power lines, pipelines and stronger bases (approved, nothing built; don't start before the user says so)
- `PHASE4.md`: the strategic layer's build plan (finished, a record), with what of Phase 5 is already built under F4
- `LOGISTICS_PLAN.md`: the build plan for logistics and repairs (convoys, the Vehicle Repair Depot, field repair): task order, decisions and progress
- `STYLE_GUIDE.md`: art and audio rules, asset specs, generation prompts
- `UI_GUIDE.md`: interface rules for battles and the strategic layer: layout, colors, icons, components.
  Follow it for any interface change, and go through its checklist (section 12) before reporting

If code and docs disagree, raise it with the user; update the docs when a design decision changes.

## Tech

- Godot 4.8, .NET edition; C# for gameplay and simulation.
- Windows only; Direct3D 12 renderer (Forward+).
- Follow the architecture rules in `DESIGN.md` section 3: battles start from a battle setup and
  end with a battle result; one shared data model; tech as stat modifiers; generated battle maps;
  everything serializes; energy is data; simulations run headless.

## Working agreements

- The user is the playtester and art director. Share screenshots and short summaries of what
  changed and what to look at.
- Whenever you ask the user to playtest, or tell them something is ready to play, give them the exact command
  that starts the right copy: one line in a `powershell` block, with the full path to that copy's `run.ps1`, so it
  works from any folder. First check that the copy is at the commit to be tested and starts without errors. Say
  which branch and commit it is, and whether old saves load. Put this rule in the brief of every session you start.
- Work on a branch; the user approves merges to `main`.
- Don't generate more 3D models until the user asks: gameplay comes first. Generated models exist for
  the headquarters, refinery, forward operating base and every vehicle; other buildings, and any new unit or
  building, use a gray-box model. Generation is paid (Tripo), so confirm the cost first.
- Unit and faction designs are original. Never name real vehicles in generation prompts, and
  never copy content (names, units, art, maps) from existing games.

## Testing

Run what the change can break, not everything every time.

- While working: `dotnet run --project src/LogRts.SimTests -- <name> <name>` (tests whose names
  contain any of those). Before reporting: the whole set, which runs in parallel.
- In-game test: `.\run.ps1 --inputtest --only=<section>+<section>` for the parts of the interface
  that changed (controls, base, combat, operation, engineers, companies, campaign). Run all sections before
  a commit or when input handling, `Main` or the HUD's shared parts changed.
- While the user is playing, run it without a window: Godot with `--headless --path game -- --inputtest --only=...`
  (no screenshots that way).
- Screenshots (`--inputtest=<folder>`) only when there is something new to look at; with them the
  test also plays slow steps that exist just to be photographed.
- `-- duel` (whole battles between two computer opponents, run with `-c Release`) after changes to
  the AI opponent; `--check=N` holds them to milestone N's limits, `--log=FOLDER` writes what each did.
- `-- bench` only after changes to movement, combat, convoys or anything done every tick.
- New in-game checks are for input and interface; game rules go in the headless tests. Prefer
  adding to a section's existing battle over starting another, and remove checks that another
  test already covers.
- Every new feature comes with its tests written this way; the steps are at the top of
  `src/LogRts.SimTests/Tests.cs` (`// Adding a test`) and of `game/scripts/InputTest.cs`.
- If the whole run gets noticeably slower (sim tests over 20 s, in-game over 1 minute without
  screenshots), find out why before adding more.

## Open duel checks (documented; they never block a task)

Three duel checks don't pass yet: `--check=4` (both sides lost trucks), `--check=5` (a headquarters destroyed by
minute 120; the first assault is on time since 2026-12-22) and `--check=6` (hard against easy: a decisive battle of the right length). The
figures and what is known about the causes are in `AI_TASKS.md`, section "Open duel checks". The user expects later
features to help, and will say when to work on them.

- Still run them when a change could affect them (`-- duel` after AI changes), and report the figure, in one line,
  e.g. "Open duel checks: 4 at 5 of 8 (needs 6), 5 at 9 and 2 of 16, 6 at 3 and 2 of 16". Do this every time.
- They never block ticking a task, finishing a milestone or merging. They are not a reason to stop, report a failure
  or leave a task unfinished.
- Make no effort to get them to pass, and don't tune the AI for them, unless the user explicitly says to. Changes that
  happen to move them are fine; report what they did. A change that makes one clearly worse is still worth a line.
- Every other failure (tests, `--check=3`, in-game sections) is still a real failure to deal with.
