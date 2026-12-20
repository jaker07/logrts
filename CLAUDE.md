# LogRTS: notes for Claude

Single-player near-future military strategy game for Windows: real-time 3D battles inside a
turn-based strategic campaign, with logistics, production, and energy at the center.
Built for one player on one PC; no multiplayer, no Mac/Linux.

## Design docs (read the relevant one before changing behavior)

- `DESIGN.md`: overall structure, battle layer, economy and energy, phases, risks
- `CAMPAIGN.md`: turn-based strategic layer
- `UNITS.md`: units, control network, electronic warfare, cyber, drones
- `STYLE_GUIDE.md`: art and audio rules, asset specs, generation prompts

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
- Don't generate more 3D models until the user asks: gameplay comes first. Keep the five generated
  models; every other unit and building, including new ones, uses a gray-box model.
- Unit and faction designs are original. Never name real vehicles in generation prompts, and
  never copy content (names, units, art, maps) from existing games.
