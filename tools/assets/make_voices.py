"""Speaks the lines in game/data/voices.json and writes them to game/assets/audio/ as radio chatter.

    ..\\tools\\venv-voices\\Scripts\\python.exe tools/assets/make_voices.py [role ...] [--model=DIR]

Voices come from Kokoro (Apache 2.0 weights), run locally through kokoro-onnx, so nothing leaves the PC. Each line is
band-limited like a radio, lightly distorted, given a noise floor and a squelch burst at both ends. The robot role is
also ring-modulated and bit-crushed. A role or "announcer" on the command line renders just those; with none, all.
The output is the same every run except for what Kokoro itself varies (nothing, in practice).

Setup, once (Python 3.14; the models are about 340 MB):

    python -m venv ..\\tools\\venv-voices
    ..\\tools\\venv-voices\\Scripts\\python.exe -m pip install kokoro-onnx soundfile numpy scipy
    # kokoro-v1.0.onnx and voices-v1.0.bin from the kokoro-onnx "model-files-v1.0" release go in ..\\tools\\kokoro-models
"""
import json
import sys
import zlib
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "game" / "assets" / "audio"
DATA = ROOT / "game" / "data" / "voices.json"


def load_lines():
    text = "\n".join(l for l in DATA.read_text(encoding="utf-8").splitlines() if not l.lstrip().startswith("//"))
    return json.loads(text)


def trim(x, rate):
    """Cuts the silence off both ends, keeping a breath of it."""
    loud = np.flatnonzero(np.abs(x) > 0.01 * np.abs(x).max())
    pad = int(0.03 * rate)
    return x[max(loud[0] - pad, 0): loud[-1] + pad]


def radio(x, rate, rough, robot, rng):
    """The radio treatment: a narrow band, grit, a hiss under the words and a squelch at each end."""
    x = trim(x, rate)
    if robot:
        t = np.arange(x.size) / rate
        x = x * (0.55 + 0.45 * np.sin(2 * np.pi * 70 * t))                   # ring modulation
        levels = 2 ** 6
        x = np.round(x * levels) / levels                                     # bit crush
    sos = signal.butter(4, [380, 3300], btype="bandpass", fs=rate, output="sos")
    x = signal.sosfilt(sos, x)
    x /= np.abs(x).max() + 1e-9
    drive = 1.6 + 1.4 * rough
    x = np.tanh(drive * x) / np.tanh(drive)
    hiss = signal.sosfilt(sos, rng.standard_normal(x.size)) * (0.012 + 0.012 * rough)
    x = x + hiss
    # The squelch: a burst of band-limited noise that dies away, a little longer at the end.
    def burst(seconds, level):
        n = int(seconds * rate)
        return signal.sosfilt(sos, rng.standard_normal(n)) * np.exp(-np.arange(n) / (n * 0.28)) * level
    head, tail = burst(0.07, 0.22), burst(0.12, 0.2)
    x = np.concatenate([head, x, tail])
    return x / (np.abs(x).max() + 1e-9) * 0.7  # -3 dBFS; the game sets the level


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    model = Path(next((a.split("=", 1)[1] for a in sys.argv[1:] if a.startswith("--model=")), ROOT.parent / "tools" / "kokoro-models"))
    from kokoro_onnx import Kokoro
    kokoro = Kokoro(str(model / "kokoro-v1.0.onnx"), str(model / "voices-v1.0.bin"))

    spec = load_lines()
    jobs = []  # (file stem, text, role settings)
    for role, r in spec["roles"].items():
        for kind, lines in r["lines"].items():
            jobs += [(f"vo_{role}_{kind}_{i + 1}", text, role, r) for i, text in enumerate(lines)]
    for key, lines in spec["announcer"]["lines"].items():
        jobs += [(f"vo_announcer_{key}_{i + 1}", text, "announcer", spec["announcer"]) for i, text in enumerate(lines)]

    OUT.mkdir(parents=True, exist_ok=True)
    made = 0
    for stem, text, role, r in jobs:
        if args and role not in args:
            continue
        samples, rate = kokoro.create(text, voice=r["voice"], speed=r.get("speed", 1.0), lang="en-us")
        rng = np.random.default_rng(zlib.crc32(stem.encode()))
        x = radio(np.asarray(samples, dtype=np.float64), rate, r.get("radio", 1.0), r.get("robot", False), rng)
        sf.write(OUT / f"{stem}.ogg", x.astype(np.float32), rate, format="OGG", subtype="VORBIS")
        made += 1
        print(f"{stem}: {text!r} {x.size / rate:.2f}s")
    print(f"{made} lines written to {OUT}")


if __name__ == "__main__":
    main()
