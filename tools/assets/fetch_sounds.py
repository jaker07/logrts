"""Finds and prepares recorded sounds for game/assets/audio/. Only Creative Commons 0 sounds from Freesound
(or files you give it), so nothing needs credit; every sound taken is logged in game/assets/audio/SOURCES.md.

    python tools/assets/fetch_sounds.py search "diesel engine idle loop" [--min=3] [--max=60] [--n=15]
    python tools/assets/fetch_sounds.py get 123456 engine_truck --loop [--replace] [--from=FILE] [--start=2.0] [--end=9.0] [--gain=-3]

`search` lists CC0 sounds, most downloaded first, with a link to listen to each on freesound.org. `get` downloads
the sound's high-quality preview (an .ogg, no login needed), makes it mono, trims the silence, evens it out and writes
game/assets/audio/<game id>_<n>.ogg. --music keeps stereo, loops with a 2 s crossfade and evens out loudness. With --loop the ends are crossfaded so it repeats without a click. --replace first
deletes the synthesized placeholder files of that sound. --from=FILE uses a file you downloaded yourself (say, from the
Sonniss GDC bundle); give its source and license with --by=NAME --license=TEXT --url=URL.

Needs a free API key from https://freesound.org/apiv2/apply (a token, not OAuth), kept in your user environment so it
never ends up in the repository or a chat:

    [Environment]::SetEnvironmentVariable('FREESOUND_API_KEY', (Read-Host 'Freesound API key'), 'User')

Run it with the voice tools' Python, which has numpy, scipy and soundfile:  ..\\tools\\venv-voices\\Scripts\\python.exe
"""
import json
import os
import re
import sys
import tempfile
import urllib.parse
import urllib.request
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "game" / "assets" / "audio"
SOURCES = OUT / "SOURCES.md"
API = "https://freesound.org/apiv2"
CC0 = "Creative Commons 0"


def option(name, default=None, cast=str):
    for a in sys.argv[1:]:
        if a.startswith(f"--{name}="):
            return cast(a.split("=", 1)[1])
    return default


def flag(name):
    return f"--{name}" in sys.argv[1:]


def call(path, **params):
    key = os.environ.get("FREESOUND_API_KEY")
    if not key:
        sys.exit("Set FREESOUND_API_KEY first (see the top of this file).")
    params["token"] = key
    url = f"{API}{path}?{urllib.parse.urlencode(params)}"
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "game-asset-tool"}), timeout=60) as r:
        return json.load(r)


def search():
    query = sys.argv[2]
    low, high = option("min", 1.0, float), option("max", 60.0, float)
    found = call("/search/text/", query=query, filter=f'license:"{CC0}" duration:[{low} TO {high}]',
                 sort="downloads_desc", page_size=option("n", 15, int),
                 fields="id,name,username,duration,avg_rating,num_downloads,tags,license,url")
    for s in found["results"]:
        print(f'{s["id"]:>8}  {s["duration"]:6.1f}s  {s["num_downloads"]:>6} dl  {s["name"][:48]:<48}  {s["url"]}')
    print(f'{found["count"]} CC0 matches')


def prepare(x, rate, loop, start, end, gain, music=False):
    if x.ndim > 1 and not music:
        x = x.mean(axis=1)
    if start or end:
        x = x[int((start or 0) * rate): int(end * rate) if end else None]
    if not loop:
        loud = np.flatnonzero(np.abs(x) > 0.01 * np.abs(x).max())
        x = x[max(loud[0] - int(0.01 * rate), 0): loud[-1] + int(0.05 * rate)]
    # Rumble below the speakers' use and any DC offset.
    x = signal.sosfilt(signal.butter(2, 30, btype="highpass", fs=rate, output="sos"), x, axis=0)
    if loop:
        # Fade the last half second into the first, so the end flows into the start.
        n = min(int((2.0 if music else 0.5) * rate), len(x) // 3)
        fade = np.linspace(0, 1, n)
        if x.ndim > 1:
            fade = fade[:, None]
        # The output starts where the head ends (x[n]) and ends on the crossfade, which flows into x[n] again.
        x = np.concatenate([x[n:len(x) - n], x[len(x) - n:] * (1 - fade) + x[:n] * fade])
    if music:
        # Tracks differ a lot in loudness: even them out by RMS (-20 dBFS), then keep the peaks under the ceiling.
        x = x / (np.sqrt(np.mean(x ** 2)) + 1e-9) * 10 ** ((-20 + gain) / 20)
        x = x * min(1.0, 0.89 / (np.abs(x).max() + 1e-9))
        return x.astype(np.float32)
    x = x / (np.abs(x).max() + 1e-9) * 10 ** ((-1 + gain) / 20)
    return x.astype(np.float32)


def note(game_id, text):
    SOURCES.write_text(SOURCES.read_text(encoding="utf-8").rstrip("\n") + "\n" + text + "\n", encoding="utf-8")


def get():
    sound_id, game_id = sys.argv[2], sys.argv[3]
    loop, start, end, gain = flag("loop"), option("start", 0, float), option("end", None, float), option("gain", 0, float)
    if not re.fullmatch(r"[a-z0-9_]+", game_id):
        sys.exit("The game id is a sounds.json name such as engine_truck.")
    local = option("from")
    if local:
        path, by, lic, url = Path(local), option("by", "unknown"), option("license", "unknown"), option("url", "")
        data, rate = sf.read(path)
    else:
        info = call(f"/sounds/{sound_id}/", fields="id,name,username,license,url,previews")
        if "publicdomain/zero" not in info["license"] and CC0 not in info["license"]:
            sys.exit(f'Not CC0 ({info["license"]}); refusing.')
        by, lic, url = info["username"], "CC0", info["url"]
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "preview.ogg"
            urllib.request.urlretrieve(info["previews"]["preview-hq-ogg"], path)
            data, rate = sf.read(path)
    OUT.mkdir(parents=True, exist_ok=True)
    if flag("replace"):
        for old in OUT.glob(f"{game_id}_*.wav"):
            old.unlink()
    taken = [int(m.group(1)) for f in OUT.iterdir() if (m := re.fullmatch(rf"{game_id}_(\d+)\.(ogg|wav|mp3)", f.name))]
    number = max(taken, default=0) + 1
    music = flag("music")
    loop = loop or music
    x = prepare(data, rate, loop, start, end, gain, music)
    # Loops are 16-bit wav: Godot's Ogg decoder complains when it wraps or seeks inside these files.
    name = f"{game_id}_{number}.wav" if loop and not music else f"{game_id}_{number}.ogg"
    if loop and not music:
        sf.write(OUT / name, x, rate, subtype="PCM_16")
    else:
        # Writing a long clip to Vorbis in one call overflows libsndfile's stack on Windows; feed it in pieces.
        with sf.SoundFile(OUT / name, "w", rate, 1 if x.ndim == 1 else x.shape[1], format="OGG", subtype="VORBIS") as out:
            for i in range(0, len(x), 16384):
                out.write(x[i:i + 16384])
    note(game_id, f"| `{name}` | {by}, {url or 'local file'} (id {sound_id}); trimmed{', looped' if loop else ''}{', evened out' if music else ''} | {lic} |")
    print(f"wrote {name} ({len(x) / rate:.1f} s) and logged it in SOURCES.md")


if __name__ == "__main__":
    {"search": search, "get": get}.get(sys.argv[1] if len(sys.argv) > 1 else "", lambda: sys.exit(__doc__))()
