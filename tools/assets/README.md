# Asset pipeline

Concept image → 3D model (Tripo) → cleanup (Blender) → game (shared shader). Sounds are plain files.

## Once: tools and key

- Blender 5.2 unpacked to `..\tools\blender-5.2.6-windows-x64\` next to this repository.
- A Tripo API account and key from <https://developers.tripo3d.ai/en/keys>, with a few dollars of credit.
  Outputs belong to you only on a paid account. A concept image costs about $0.05 and a model about $0.50.
- Set the key yourself, so it never ends up in the repository or a chat:

```powershell
[Environment]::SetEnvironmentVariable('TRIPO_API_KEY', (Read-Host 'Tripo API key'), 'User')
```

## Making a model

The assets, their prompts and triangle budgets are listed in `manifest.json`.

```powershell
python tools/assets/tripo.py concept veh_mbt_heavy --count 2
```

Pick the concept you like (`art/raw/veh_mbt_heavy/`), then:

```powershell
python tools/assets/tripo.py model veh_mbt_heavy --concept 1
```

```powershell
..\tools\blender-5.2.6-windows-x64\blender.exe --background --factory-startup --python tools/assets/cleanup.py -- veh_mbt_heavy
```

```powershell
.\run.ps1 --showroom
```

If the model faces the wrong way, rerun the cleanup with `--redo --yaw=90` (or 180, 270).

`art/` is not committed. Tripo deletes results after 7 days, so `art/raw/` is the only copy.

## Turrets and cargo beds

Flags in `manifest.json` do the usual hand work:

- `"splitTurret": true` separates the turret and barrel of a model built from loose pieces, turns
  them to face forward, and seats the barrel. It worked on `veh_mbt_heavy`; check new models from
  above, because it guesses which pieces belong to the turret.
- `"cargoBed": true` finds the bed floor, adds the `cargo_0` socket, and keeps team color off the bed.

The raw Tripo models so far face +X, so their `yaw` is 90.

## Manual step (when the automatic split gets it wrong, about 10–15 minutes)

Open `art/work/<id>.blend` in Blender. The front of the vehicle points along +Y.

1. Select the turret's faces in edit mode (hover and press **L** to grab connected pieces), press **P** →
   *Selection*, and name the new object `turret`.
2. Do the same for the gun barrel and name it `barrel`. Leave the rest as `hull`.
3. Optional:
   - Team color: give the faces that should take it a new material named `team`. Without this, the
     highest upward-facing surfaces are used.
   - Pivots: add an empty named `pivot_turret` or `pivot_barrel` where the part should turn.
   - Trucks: add an empty named `cargo_0` in the middle of the cargo bed floor, so the cargo sits on it.
4. Save, and run the cleanup command again (without `--redo`, which would discard your changes).

## Sounds

Put files in `game/assets/audio/`, named after the entries in `game/data/sounds.json`: `ui_click_1.ogg`,
`ui_click_2.ogg`, and so on. `.ogg`, `.wav` and `.mp3` work. Record where each came from and its license in
`game/assets/audio/SOURCES.md`.

### Recorded sounds (CC0)

`fetch_sounds.py` searches Freesound for Creative Commons 0 sounds and turns one into a game sound (trims it,
makes it mono, crossfades loops, logs its source). It needs a free key, set the same way as the Tripo one, and the
voice tools' Python:

```powershell
[Environment]::SetEnvironmentVariable('FREESOUND_API_KEY', (Read-Host 'Freesound API key'), 'User')
..\tools\venv-voices\Scripts\python.exe tools/assets/fetch_sounds.py search "diesel truck engine loop" --min=4
..\tools\venv-voices\Scripts\python.exe tools/assets/fetch_sounds.py get 123456 engine_truck --loop --replace
```

### Voices

Unit responses and the base announcer are spoken by Kokoro, a local synthetic voice (nothing is sent anywhere), and
run through a radio filter. The lines and voices are in `game/data/voices.json`; the rendered `vo_*.ogg` files are
committed, so this is only needed to change a line:

```powershell
python -m venv ..\tools\venv-voices
..\tools\venv-voices\Scripts\python.exe -m pip install kokoro-onnx soundfile numpy scipy
# kokoro-v1.0.onnx and voices-v1.0.bin (the kokoro-onnx "model-files-v1.0" release, ~340 MB) go in ..\tools\kokoro-models
..\tools\venv-voices\Scripts\python.exe tools/assets/make_voices.py          # all, or name roles: combat announcer
```

### Synthesized placeholders

The other sounds there now are synthesized by a script (needs numpy):

```powershell
python tools/assets/synth_sounds.py
```

The interface sounds are meant to stay that way. The others are placeholders for recorded sounds: delete
a sound's `.wav` files and add yours, and the script leaves that sound alone from then on. Press the
buttons in the showroom to hear each one.

## Build icons

The interface no longer shows these: it uses drawn icons (see [UI_GUIDE.md](../../UI_GUIDE.md), section 6).

```powershell
.\run.ps1 --showroom --icons
```

## Testing without spending anything

`make_standin.py` makes a rough textured model that can stand in for a generated one:

```powershell
..\tools\blender-5.2.6-windows-x64\blender.exe --background --factory-startup --python tools/assets/make_standin.py -- $env:TEMP\tank.glb tank --parts
```

```powershell
..\tools\blender-5.2.6-windows-x64\blender.exe --background --factory-startup --python tools/assets/cleanup.py -- veh_mbt_heavy --raw=$env:TEMP\tank.glb --work=$env:TEMP\tank.blend
```

Delete `game/assets/models/veh_mbt_heavy*` afterwards.
