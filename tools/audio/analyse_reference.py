"""Measure reference recordings of a truck and write hauler_profile.json for generate_hauler_audio.py.

Usage: python analyse_reference.py <dir with reference .wav files> [out.json]

Only measurements leave this script (spectral envelopes, the strength of each engine order, how the noise in each
band pulses through one engine cycle, decay times). The recordings themselves are never copied into the project:
keep them outside the repository, like the reference drawings.

Expected files (matched by substring): "idle" (steady idle, exterior), "rev-up" (start and acceleration),
"standby" (start, then running), "chain" (pass-by with loose metal), "door" (open, then close, from inside).
"""
import glob
import json
import os
import sys
import wave

import numpy as np

SR = 44100
GRID = np.geomspace(20, 16000, 72)                    # frequencies the envelopes are stored at
MOD_BANDS = [(60, 180), (180, 400), (400, 800), (800, 1500), (1500, 2800), (2800, 5200), (5200, 11000)]
MOD_BINS = 64


def load(path):
    w = wave.open(path)
    x = np.frombuffer(w.readframes(w.getnframes()), "<i2").astype(float) / 32768
    if w.getnchannels() == 2:
        x = x.reshape(-1, 2).mean(axis=1)
    assert w.getframerate() == SR, path
    return x


def find(folder, key):
    hits = [p for p in sorted(glob.glob(os.path.join(folder, "*.wav"))) if key in os.path.basename(p)]
    assert hits, f"no reference containing '{key}' in {folder}"
    return load(hits[0])


def envelope(x, smooth_oct=1 / 3):
    """Power spectral envelope (dB re total power per Hz-normalised bin) on GRID, smoothed over a fraction of an octave."""
    n = len(x)
    X = np.abs(np.fft.rfft(x * np.hanning(n))) ** 2
    f = np.fft.rfftfreq(n, 1 / SR)
    out = []
    for g in GRID:
        lo, hi = g * 2 ** (-smooth_oct / 2), g * 2 ** (smooth_oct / 2)
        m = (f >= lo) & (f < hi)
        out.append(X[m].mean() if m.any() else 1e-20)
    out = 10 * np.log10(np.array(out) + 1e-20)
    return out - out.max()


def bandpass(x, lo, hi):
    X = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    X[(f < lo) | (f > hi)] = 0
    return np.fft.irfft(X, len(x))


def cycle_frequency(x, f_guess):
    """Refine the engine cycle frequency (firing frequency / 8) by the energy on its first 40 harmonics."""
    n = len(x)
    X = np.abs(np.fft.rfft(x * np.hanning(n))) ** 2
    df = SR / n
    best, best_f = -1, f_guess
    for fc in np.linspace(f_guess * 0.97, f_guess * 1.03, 601):
        idx = np.round(np.arange(1, 41) * fc / df).astype(int)
        e = X[idx].sum() + 0.5 * (X[idx - 1].sum() + X[idx + 1].sum())
        if e > best:
            best, best_f = e, fc
    return best_f


def orders(x, fc, count):
    """Amplitude (dB re the strongest) of each harmonic of the cycle frequency, and the noise floor between them."""
    n = len(x)
    X = np.abs(np.fft.rfft(x * np.hanning(n))) ** 2
    df = SR / n
    harm, floor = [], []
    for k in range(1, count + 1):
        c = k * fc / df
        w = max(2, int(0.18 * fc / df * (1 + k / 60)))               # widen with order: speed drift smears high orders
        i0 = int(round(c))
        harm.append(X[i0 - w:i0 + w + 1].sum())
        a, b = int(round((k + 0.5) * fc / df)), int(round((k - 0.5) * fc / df))
        fl = np.concatenate([X[a - w // 2:a + w // 2 + 1], X[b - w // 2:b + w // 2 + 1]]).mean() * (2 * w + 1)
        floor.append(fl)
    harm, floor = np.array(harm), np.array(floor)
    clean = np.maximum(harm - floor, floor * 0.05)
    return 10 * np.log10(clean / clean.max()), 10 * np.log10(floor.sum() / clean.sum())


def modulation(x, fc):
    """How the level in each band moves through one engine cycle: bands x MOD_BINS, mean 1. Best 2-second window."""
    best = None
    seg = int(2.0 * SR)
    for s0 in range(0, len(x) - seg, seg // 2):
        s = x[s0:s0 + seg]
        wide = np.abs(bandpass(s, 300, 4000))
        # local period from the autocorrelation of the broadband envelope
        e = wide - wide.mean()
        E = np.fft.rfft(e, 2 * len(e))
        ac = np.fft.irfft(E * np.conj(E))[:len(e)]
        p0 = SR / fc
        lo, hi = int(p0 * 0.96), int(p0 * 1.04)
        period = lo + int(np.argmax(ac[lo:hi]))
        depth = ac[period] / (ac[0] + 1e-20)
        if best is None or depth > best[0]:
            best = (depth, s, period)
    depth, s, period = best
    cycles = len(s) // period
    prof = []
    for lo, hi in MOD_BANDS:
        env = np.abs(bandpass(s, lo, hi)) ** 2
        fold = env[:cycles * period].reshape(cycles, period).mean(axis=0)
        bins = fold[:(period // MOD_BINS) * MOD_BINS].reshape(MOD_BINS, -1).mean(axis=1)
        prof.append(np.sqrt(bins / bins.mean()))
    return np.array(prof), float(depth), SR / period


def decay_time(x):
    """Seconds for the smoothed level to fall 20 dB from its peak."""
    e = np.convolve(x * x, np.ones(441) / 441, mode="same")
    i = int(np.argmax(e))
    below = np.nonzero(e[i:] < e[i] * 0.01)[0]
    return float(below[0] / SR) if len(below) else float((len(x) - i) / SR)


def main():
    folder = sys.argv[1]
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "hauler_profile.json")
    prof = {"grid_hz": GRID.round(2).tolist(), "mod_bands_hz": MOD_BANDS}

    idle = find(folder, "idle")[int(0.5 * SR):]
    X = np.abs(np.fft.rfft(idle * np.hanning(len(idle))))
    f = np.fft.rfftfreq(len(idle), 1 / SR)
    m = (f > 30) & (f < 120)
    f_fire = f[m][np.argmax(X[m])]
    fc = cycle_frequency(idle, f_fire / 8)
    odb, noise_ratio = orders(idle, fc, 96)
    mod, depth, fc_local = modulation(idle, fc)
    prof["idle"] = dict(rpm=round(fc * 120, 1), cycle_hz=round(fc, 4), envelope_db=envelope(idle).round(2).tolist(),
                        orders_db=odb.round(2).tolist(), noise_to_harmonic_db=round(float(noise_ratio), 2),
                        modulation=mod.round(3).tolist(), modulation_depth=round(depth, 3))
    print(f"idle: firing {f_fire:.1f} Hz, cycle {fc:.3f} Hz = {fc * 120:.0f} rpm, noise/harmonic {noise_ratio:.1f} dB, cycle periodicity {depth:.2f}")
    print("  strongest orders (x cycle):", (np.argsort(odb)[-10:][::-1] + 1).tolist())

    rev = find(folder, "rev-up")
    load_part = rev[int(2.0 * SR):int(6.0 * SR)]
    X = np.abs(np.fft.rfft(load_part * np.hanning(len(load_part))))
    f = np.fft.rfftfreq(len(load_part), 1 / SR)
    m = (f > 60) & (f < 260)
    prof["load"] = dict(firing_hz=round(float(f[m][np.argmax(X[m])]), 1), envelope_db=envelope(load_part).round(2).tolist())
    prof["starter"] = dict(envelope_db=envelope(find(folder, "standby")[:int(0.42 * SR)], 1 / 2).round(2).tolist())
    print(f"load: strongest low partial {prof['load']['firing_hz']} Hz")

    chain = find(folder, "chain")
    prof["chain"] = dict(envelope_db=envelope(bandpass(chain[int(2.5 * SR):int(5.5 * SR)], 900, 20000), 1 / 2).round(2).tolist())

    door = find(folder, "door")
    e = np.convolve(door * door, np.ones(2205) / 2205, mode="same")
    loud = np.nonzero(e > e.max() * 0.02)[0]
    gaps = np.nonzero(np.diff(loud) > 0.25 * SR)[0]
    split = (loud[gaps[-1]] + loud[gaps[-1] + 1]) // 2 if len(gaps) else len(door) // 2
    op, cl = door[:split], door[split:]
    prof["door_open"] = dict(envelope_db=envelope(op, 1 / 2).round(2).tolist(), decay_s=round(decay_time(op), 3))
    prof["door_close"] = dict(envelope_db=envelope(cl, 1 / 2).round(2).tolist(), decay_s=round(decay_time(cl), 3))
    print(f"door: split at {split / SR:.2f} s, open decay {prof['door_open']['decay_s']} s, close decay {prof['door_close']['decay_s']} s")

    json.dump(prof, open(out, "w"), indent=1)
    print("wrote", out, os.path.getsize(out), "bytes")


if __name__ == "__main__":
    main()
