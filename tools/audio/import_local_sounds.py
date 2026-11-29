"""Copy sounds you have on your own machine into the truck's sound library as LOCAL placeholders.

Usage: python import_local_sounds.py <folder of .wav files> [out_dir]
Default out_dir: Assets/_Project/Audio/Vehicles/Hauler/Local   (git-ignored: these files never leave your machine)

For sounds extracted from another game or from a sound mod: fine for hearing how the truck feels while you look for
recordings you may ship, not fine to publish. The scene builder prefers a file in Local/ over one of the same name
in the main library, so deleting a file here brings back the shipped clip (or silence).

MAP says which source file becomes which library clip. A source name ending in * takes every match as takes _1, _2…
"""
import glob
import os
import struct
import sys
import wave

import numpy as np

SR = 44100
SRC = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio", "Vehicles", "Hauler", "Local")

# library clip        source file(s)                         loop?   RMS
MAP = [
    ("creak_soft",       "suspension_skew_soft-*",            False, 0.06),   # the chassis working on its springs, gently
    ("creak_hard",       "suspension_skew_hard-*",            False, 0.08),   # and thrown about (tools/audio/extract_bank_fadpcm.pl pulls both sets straight from the bank bank)
    ("suspension_thump", "wheeled_vehicle_fall_suspension-*", False, 0.14),
    ("tyre_roll",        "wheels_slow-001",                   True,  0.09),
    ("tyre_scrub",       "wheels_gravel_66",                  True,  0.08),
    ("tyre_mud",         "surface_mud",                       True,  0.09),
    ("gear_grind",       "gear_grind_load-*",                 False, 0.12),
    ("engine_stop",      "engine_stop_load",                  False, 0.10),   # a diesel running down from tick-over
    ("engine_stall",     "ZBD04A_engine_stop_ext",            False, 0.12),   # the shortest, hardest stop of the set
    ("wind",             "wind-002",                          True,  0.07),   # air over the cab at speed
    ("relay_tick_1",     "select_tross",                      False, 0.10, dict(trim=(0.040, 0.150))),              # flasher relay closing
    ("relay_tock_1",     "select_tross",                      False, 0.08, dict(trim=(0.040, 0.150), pitch=0.78)),  # and opening: the same click, lower
    ("switch_click_1",   "manual_light_start_mechanic-003",   False, 0.09, dict(trim=(0.0, 0.13), pitch=1.5)),
    ("switch_click_2",   "manual_light_stop_mechanic-001",    False, 0.09, dict(trim=(0.10, 0.22), pitch=1.6)),
    ("fuel_primer",      "transformer",                       True,  0.06, dict(trim=(0.5, 7.3), pitch=1.5)),       # electric lift pump humming with the ignition on
    ("ambient_forest",   "amb_forest",                        True,  0.035),  # the scene's bed: trees, birds
    ("ambient_wind",     "wind-003",                          True,  0.05),   # gusts over open ground
]


def load(path):
    w = wave.open(path)
    x = np.frombuffer(w.readframes(w.getnframes()), "<i2").astype(float) / 32768
    if w.getnchannels() == 2:
        x = x.reshape(-1, 2).mean(axis=1)
    if w.getframerate() != SR:
        x = np.interp(np.arange(0, len(x), w.getframerate() / SR), np.arange(len(x)), x)
    return x


def save(name, x, rms):
    x = x - np.mean(x)
    x *= rms / (np.sqrt(np.mean(x * x)) + 1e-12)
    m = np.max(np.abs(x))
    if m > 0.97:
        x *= 0.97 / m
    data = (x * 32767).astype("<i2").tobytes()
    with open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.write(b"RIFF" + struct.pack("<I", 36 + len(data)) + b"WAVEfmt " + struct.pack("<IHHIIHH", 16, 1, 1, SR, SR * 2, 2, 16) + b"data" + struct.pack("<I", len(data)) + data)


def seamless(x, xf=0.2):
    """Cross-fade the end into the start unless the file already loops cleanly."""
    if abs(x[0] - x[-1]) < 0.02 and abs(x[1] - x[0] - (x[-1] - x[-2])) < 0.02:
        return x
    n = int(xf * SR)
    body = x[n:-n].copy()
    w = np.sin(np.linspace(0, np.pi / 2, n)) ** 2
    body[:n] = body[:n] * w + x[-n:] * (1 - w)
    return body


os.makedirs(OUT, exist_ok=True)
for old in glob.glob(os.path.join(OUT, "*.wav")):
    os.remove(old)
done = 0
for clip, pattern, loop, rms, *more in MAP:
    o = more[0] if more else {}
    files = sorted(glob.glob(os.path.join(SRC, pattern + ".wav")))
    if not files:
        print(f"  {clip}: no '{pattern}.wav' in {SRC}")
        continue
    many = pattern.endswith("*")
    for i, path in enumerate(files, start=1):
        x = load(path)
        if "trim" in o:
            x = x[int(o["trim"][0] * SR):int(o["trim"][1] * SR)]
        if "pitch" in o:      # resample: pitch and length change together, as a tape would
            x = np.interp(np.arange(0, len(x) - 1, o["pitch"]), np.arange(len(x)), x)
        if not loop:          # no click at either end
            n = min(len(x) // 4, int(0.004 * SR))
            x[:n] *= np.linspace(0, 1, n); x[-n:] *= np.linspace(1, 0, n)
        if loop:
            x = seamless(x)
        name = f"{clip}_{i}" if many else clip
        save(name, x, rms)
        done += 1
        print(f"  {name:20s} {len(x) / SR:5.1f} s  <- {os.path.basename(path)}")
        if not many:
            break
print(f"{done} local clips -> {os.path.abspath(OUT)}")
