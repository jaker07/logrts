# LogRTS: notes for Claude

Single-player near-future military strategy game for Windows: real-time 3D battles inside a
turn-based strategic campaign, with logistics, production, and energy at the center.
Built for one player on one PC; no multiplayer, no Mac/Linux.

## Design docs (read the relevant one before changing behavior)

- `DESIGN.md`: overall structure, battle layer, economy and energy, phases, risks
- `CAMPAIGN.md`: turn-based strategic layer
- `UNITS.md`: units, control network, electronic warfare, cyber, drones
- `AI_OPPONENT.md`: the AI opponent in real-time battles: rules, code structure, figures
- `AI_TASKS.md`: its build tasks, one per session, with the rules for doing them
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
- Work on a branch; the user approves merges to `main`.
- Don't generate more 3D models until the user asks: gameplay comes first. Generated models exist for
  the headquarters, refinery, forward depot and every vehicle; other buildings, and any new unit or
  building, use a gray-box model. Generation is paid (Tripo), so confirm the cost first.
- Unit and faction designs are original. Never name real vehicles in generation prompts, and
  never copy content (names, units, art, maps) from existing games.

## Testing

Run what the change can break, not everything every time.

- While working: `dotnet run --project src/LogRts.SimTests -- <name> <name>` (tests whose names
  contain any of those). Before reporting: the whole set, which runs in parallel.
- In-game test: `.\run.ps1 --inputtest --only=<section>+<section>` for the parts of the interface
  that changed (controls, base, combat, operation, engineers, companies). Run all sections before
  a commit or when input handling, `Main` or the HUD's shared parts changed.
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

## Known open failure: the milestone 4 raid check (until the user says otherwise)

`-- duel --check=4` fails ("both sides lost trucks": 5 of 8 battles, needs 6). The user will fix it later and
doesn't want it to hold up other work.

- Don't try to fix it, and don't treat it as a reason to stop, report a failure or leave a task unfinished.
- Don't tune the raid, scouting, defense or force rules to get it to pass. Other changes that happen to
  affect it are fine; just report what the check did.
- Whenever a run skips it or it fails (`--check=4`, a whole-set run, a duel after AI changes), say so in
  the chat that turn: one line with the figure it reached, e.g. "Skipped the known raid check: 5 of 8
  (needs 6)", so the user can pick it up later. Do this every time, even if nothing changed.
- Every other failure (tests, `--check=3`, in-game sections) is still a real failure to deal with.
