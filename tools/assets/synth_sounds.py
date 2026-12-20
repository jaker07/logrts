"""Synthesizes the game's sounds into game/assets/audio/, as listed in game/data/sounds.json.

    python tools/assets/synth_sounds.py [id ...]

The interface sounds are meant to stay synthesized; the others are placeholders until recorded sounds
replace them. A sound that has any audio file this script didn't write is left alone, so to replace one,
delete its .wav files here and add yours. Needs numpy. The output is the same every run.
"""
import json
import re
import sys
import wave
import zlib
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "game" / "assets" / "audio"
RATE = 44100


def times(seconds):
    return np.arange(int(seconds * RATE)) / RATE


def noise(rng, seconds, low, high, tilt=0.0):
    """Noise between two frequencies, falling off by `tilt` (1 = pink-ish, 2 = rumbly). It is built from a
    spectrum, so it repeats without a seam."""
    n = int(seconds * RATE)
    f = np.fft.rfftfreq(n, 1 / RATE)
    gain = 1 / np.maximum(f, 20) ** (tilt / 2)
    gain *= 1 / (1 + (low / np.maximum(f, 1e-3)) ** 6) / (1 + (f / high) ** 6)
    gain[0] = 0
    spectrum = gain * (rng.standard_normal(f.size) + 1j * rng.standard_normal(f.size))
    signal = np.fft.irfft(spectrum, n)
    return signal / (np.abs(signal).max() + 1e-9)


def tone(freq, seconds, harmonics=(1.0,)):
    t = times(seconds)
    return sum(a * np.sin(2 * np.pi * freq * (k + 1) * t) for k, a in enumerate(harmonics))


def sweep(start, end, seconds):
    t = times(seconds)
    freq = end + (start - end) * np.exp(-t * 6 / seconds)
    return np.sin(2 * np.pi * np.cumsum(freq) / RATE)


def envelope(signal, attack=0.002, decay=0.1):
    t = np.arange(signal.size) / RATE
    env = np.minimum(t / attack, 1) * np.exp(-np.maximum(t - attack, 0) / decay)
    end = min(int(0.005 * RATE), signal.size)
    env[-end:] *= np.linspace(1, 0, end)
    return signal * env


def mix(seconds, *layers):
    """Adds (start time, signal) pairs into one buffer."""
    out = np.zeros(int(seconds * RATE))
    for start, signal in layers:
        at = int(start * RATE)
        length = min(signal.size, out.size - at)
        out[at:at + length] += signal[:length]
    return out


def around(seconds, *layers):
    """Like mix, but whatever runs past the end wraps to the start, so loops stay seamless."""
    out = np.zeros(int(seconds * RATE))
    for start, signal in layers:
        np.add.at(out, (np.arange(signal.size) + int(start * RATE)) % out.size, signal)
    return out


def clank(rng, base, decay):
    """Struck metal: a handful of partials that aren't whole multiples of each other."""
    ratios = (1.0, 2.32, 3.86, 5.11)
    ring = sum(tone(base * r * rng.uniform(0.97, 1.03), decay * 5) / (i + 1) for i, r in enumerate(ratios))
    return envelope(ring, 0.001, decay) + 0.6 * envelope(noise(rng, decay * 5, 800, 5000), 0.001, decay / 6)


def radio(rng, notes):
    """Short radio blips with a burst of squelch before and after."""
    squelch = lambda: 0.35 * envelope(noise(rng, 0.045, 700, 3500), 0.002, 0.02)
    layers = [(0, squelch())]
    for i, freq in enumerate(notes):
        layers.append((0.04 + i * 0.075, envelope(tone(freq, 0.07, (1, 0.25)), 0.004, 0.04)))
    layers.append((0.04 + len(notes) * 0.075, squelch()))
    return mix(0.1 + len(notes) * 0.075, *layers)


def chime(notes, gap, decay):
    layers = [(i * gap, envelope(tone(f, decay * 4, (1, 0.3, 0.1)), 0.005, decay)) for i, f in enumerate(notes)]
    return mix(gap * len(notes) + decay * 4, *layers)


def engine(rng, seconds, firing, body, roar, clatter):
    """Firing pulses at a steady rate, a bed of rumble, and tracks or tires."""
    pulses = []
    for i in range(int(seconds * firing)):
        strength = rng.uniform(0.75, 1.0) * (1.0 if i % 2 == 0 else 0.7)
        pulse = envelope(tone(body * rng.uniform(0.98, 1.02), 0.12, (1, 0.6, 0.35, 0.2)), 0.004, 0.6 / firing)
        pulses.append((i / firing, strength * pulse))
    out = around(seconds, *pulses)
    out /= np.abs(out).max()
    out += roar * noise(rng, seconds, 40, 700, 1.5)
    ticks = []
    for i in range(int(seconds * 14)):
        tick = envelope(noise(rng, 0.04, 900, 3500), 0.001, 0.008)
        ticks.append((i / 14 + rng.uniform(0, 0.012), rng.uniform(0.5, 1) * tick))
    return out + clatter * around(seconds, *ticks)


def ui_click(rng, v):
    return mix(0.06, (0, envelope(tone(1500, 0.05), 0.001, 0.008)), (0, 0.4 * envelope(noise(rng, 0.03, 1500, 6000), 0.001, 0.004)))


def ui_confirm(rng, v):
    return chime((660, 990), 0.07, 0.05)


def ui_error(rng, v):
    buzz = lambda f: envelope(tone(f, 0.12, (1, 0, 0.45, 0, 0.2)), 0.004, 0.09)
    return mix(0.28, (0, buzz(220)), (0.13, buzz(175)))


def ui_alert(rng, v):
    pair = [(i * 0.22 + j * 0.1, envelope(tone(f, 0.1, (1, 0.35)), 0.006, 0.07))
            for i in range(3) for j, f in enumerate((880, 660))]
    return mix(0.72, *pair)


def select_unit(rng, v):
    return radio(rng, [(1050,), (1180,), (940,)][v])


def move_order(rng, v):
    return radio(rng, [(820, 1230), (740, 1110), (880, 1320)][v])


def place_building(rng, v):
    thud = envelope(sweep(130, 42 + 6 * v, 0.5), 0.003, 0.14)
    gravel = envelope(noise(rng, 0.5, 200, 2500, 0.8), 0.01, 0.12)
    return mix(0.6, (0, thud), (0.01, 0.55 * gravel), (0.09, 0.25 * clank(rng, 260 + 30 * v, 0.06)))


def place_road(rng, v):
    grains = [(rng.uniform(0, 0.18), rng.uniform(0.3, 1) * envelope(noise(rng, 0.04, 500, 4000), 0.001, 0.01)) for _ in range(22)]
    return mix(0.3, (0, 0.5 * envelope(sweep(110, 60, 0.2), 0.003, 0.05)), *grains)


def construction_complete(rng, v):
    return mix(1.1, (0, 0.5 * clank(rng, 420, 0.07)), (0.08, chime((523, 659, 784), 0.11, 0.16)))


def unit_ready(rng, v):
    return chime((392, 523, 523), 0.12, 0.12)


def truck_load(rng, v):
    return mix(0.45, (0, clank(rng, 300 + 45 * v, 0.07)), (0.11 + 0.02 * v, 0.6 * clank(rng, 210 + 25 * v, 0.05)),
               (0, 0.7 * envelope(sweep(150, 70, 0.3), 0.002, 0.07)))


def cannon_fire(rng, v):
    crack = envelope(noise(rng, 0.25, 300, 6000, 0.4), 0.001, 0.025)
    boom = envelope(sweep(150 - 8 * v, 38, 1.0), 0.002, 0.22)
    body = envelope(noise(rng, 1.4, 40, 900, 1.4), 0.004, 0.28)
    return np.tanh(1.6 * mix(1.5, (0, crack), (0, boom), (0, 0.9 * body)))


def explosion(rng, v):
    blast = envelope(noise(rng, 1.0, 60, 3500, 0.9), 0.002, 0.16)
    boom = envelope(sweep(100 - 6 * v, 30, 1.6), 0.004, 0.45)
    roll = envelope(noise(rng, 2.4, 30, 450, 1.8), 0.05, 0.65)
    debris = [(rng.uniform(0.15, 1.3), rng.uniform(0.05, 0.22) * envelope(noise(rng, 0.08, 700, 4000), 0.001, 0.015)) for _ in range(30)]
    return np.tanh(1.5 * mix(2.5, (0, blast), (0, boom), (0.02, roll), *debris))


def amb_wind(rng, v):
    t = times(12)
    gusts = 0.65 + 0.2 * np.sin(2 * np.pi * t / 12) + 0.15 * np.sin(2 * np.pi * 3 * t / 12 + 2)
    whistle = (0.6 + 0.4 * np.sin(2 * np.pi * 2 * t / 12 + 1)) * noise(rng, 12, 350, 900, 1.0)
    return gusts * noise(rng, 12, 60, 500, 1.6) + 0.15 * whistle


def amb_refinery(rng, v):
    pumps = [(i * 1.0, envelope(sweep(95, 55, 0.3), 0.01, 0.09)) for i in range(6)]
    pumps += [(i * 1.0 + 0.5, 0.45 * envelope(noise(rng, 0.35, 400, 2200), 0.05, 0.1)) for i in range(6)]
    return 0.8 * around(6, *pumps) + 0.3 * noise(rng, 6, 200, 2600, 1.2) + 0.12 * tone(100, 6, (1, 0.5, 0.25))


def amb_factory(rng, v):
    hits = [(at, rng.uniform(0.25, 0.5) * clank(rng, rng.uniform(240, 520), 0.07)) for at in (0.4, 1.9, 2.25, 3.7, 5.1)]
    conveyor = [(i / 6, 0.12 * envelope(noise(rng, 0.05, 700, 3000), 0.001, 0.012)) for i in range(36)]
    return around(6, *hits, *conveyor) + 0.55 * noise(rng, 6, 50, 900, 1.6)


def amb_generator(rng, v):
    return 0.8 * engine(rng, 4, 25, 50, 0.3, 0.02) + 0.2 * tone(100, 4, (1, 0.6, 0.3, 0.15))


def engine_tank(rng, v):
    return engine(rng, 3, 24, 46, 0.5, 0.3)


def engine_truck(rng, v):
    return engine(rng, 3, 36, 68, 0.35, 0.05)


def engine_recon(rng, v):
    return engine(rng, 3, 52, 96, 0.3, 0.03)


def engine_robot(rng, v):
    t = times(2)
    wobble = 1.5 * np.sin(2 * np.pi * 4 * t)
    whine = np.sin(2 * np.pi * 420 * t + wobble) + 0.4 * np.sin(2 * np.pi * 840 * t + 2 * wobble) + 0.15 * np.sin(2 * np.pi * 1260 * t)
    ticks = [(i / 12, envelope(noise(rng, 0.03, 700, 3000), 0.001, 0.006)) for i in range(24)]
    return 0.35 * whine + 0.6 * around(2, *ticks) + 0.25 * noise(rng, 2, 100, 1200, 1.0)


# How many variations to write; everything else gets one.
VARIATIONS = {"select_unit": 3, "move_order": 3, "place_building": 3, "place_road": 3, "truck_load": 3,
              "cannon_fire": 4, "explosion": 4}


def write(path, signal, loop):
    if loop:  # Loops are matched by loudness so none sticks out; one-shots by their peak.
        signal = signal * min(0.13 / np.sqrt(np.mean(signal ** 2)), 0.9 / np.abs(signal).max())
    else:
        signal = signal * 0.8 / np.abs(signal).max()
    with wave.open(str(path), "wb") as out:
        out.setnchannels(1)
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes((signal * 32767).astype("<i2").tobytes())


def main(wanted):
    text = (ROOT / "game" / "data" / "sounds.json").read_text(encoding="utf-8")
    defs = json.loads(re.sub(r"^\s*//.*$", "", text, flags=re.M))
    OUT.mkdir(parents=True, exist_ok=True)
    ledger = OUT / "synthesized.json"
    ours = set(json.loads(ledger.read_text())) if ledger.exists() else set()

    for name, sound in defs.items():
        if wanted and name not in wanted:
            continue
        make = globals().get(name)
        if make is None:
            print(f"{name}: no recipe, skipped")
            continue
        files = [f for f in OUT.iterdir() if re.fullmatch(rf"{name}(_\d+)?\.(ogg|wav|mp3)", f.name)]
        if any(f.name not in ours for f in files):
            print(f"{name}: has its own files, left alone")
            continue
        for v in range(VARIATIONS.get(name, 1)):
            rng = np.random.default_rng([zlib.crc32(name.encode()), v])
            file = f"{name}_{v + 1}.wav"
            write(OUT / file, make(rng, v), sound.get("loop", False))
            ours.add(file)
        print(f"{name}: {VARIATIONS.get(name, 1)} file(s)")

    ledger.write_text(json.dumps(sorted(f for f in ours if (OUT / f).exists()), indent=1) + "\n")


if __name__ == "__main__":
    main(set(sys.argv[1:]))
