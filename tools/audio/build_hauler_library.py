"""Cut field recordings of the truck into the game's sound library. Nothing here is synthesised.

Usage: python build_hauler_library.py <folder with the source recordings> [out_dir]
Needs numpy and ffmpeg. Default out_dir: Assets/_Project/Audio/Vehicles/Hauler

Sources are matched by a word in the file name:
    with-trailer    long recording with a steady tick-over      -> engine loop (the slowest)
    idle-soft   steady low idle                      -> engine loop
    idle-loud   steady fast idle                     -> engine loop
    accelerate-01   start, fast idle, rev-up, a long steady hold   -> two engine loops, a start
    accelerate-02   start and pull away              -> a start
    standby     starter, catch, settle               -> starter click, cranking loop, a start
    chain       pass-by with loose chains            -> rattle loop
    door        cab door open, then close            -> door open, door close
    fs_399461, fs_86234, fs_199455   CC0 recordings from Freesound (see CC0_SOURCES) -> cab creaks, cab rattle

Engine loops: the script finds the stretches where the engine holds one speed, measures that speed from the
period of the engine cycle, and cuts a loop a whole number of cycles long with its ends cross-faded where they
match best. The speed goes in the file name (engine_0804.wav = 804 rpm); the game cross-fades between loops by
crank speed and bends the pitch, so four real speeds cover the whole range.

Run-down and stall have no recording: they are the real idle loop slowed to a stop, not a synthesiser.

LICENCE: only run this on recordings you have the right to ship. Preview files from a sound library are for
auditioning; buy the full files (they will also sound better than 128 kbit previews) before releasing a build.
"""
import glob
import json
import os
import subprocess
import sys

import numpy as np

SR = 44100
SRC = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio", "Vehicles", "Hauler")
LEVEL = 0.10          # RMS every loop is brought to; the game sets relative levels
# Public-domain (CC0) recordings from freesound.org used for the cab. No attribution is required; it is kept anyway.
CC0_SOURCES = {
    "fs_399461": dict(title="truck-squeaks.flac", author="yurkobb", url="https://freesound.org/people/yurkobb/sounds/399461/"),
    "fs_86234": dict(title="Car_Suspension_Creak.aif", author="nmscher", url="https://freesound.org/people/nmscher/sounds/86234/"),
    "fs_199455": dict(title="Truck Rattle FF657.aif", author="martinimeniscus", url="https://freesound.org/people/martinimeniscus/sounds/199455/"),
}
manifest = {"cc0_sources": CC0_SOURCES, "source_note": "cut from field recordings by tools/audio/build_hauler_library.py", "clips": {}}


def source(key):
    hits = [p for p in sorted(glob.glob(os.path.join(SRC, "*"))) if key in os.path.basename(p).lower() and p.lower().endswith((".mp3", ".wav", ".flac", ".ogg", ".m4a"))]
    if not hits:
        print(f"  (no source containing '{key}': skipped)")
        return None
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", hits[0], "-ac", "1", "-ar", str(SR), "-f", "s16le", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(raw, "<i2").astype(float) / 32768


def cut(x, t0, t1):
    return x[int(t0 * SR):int(t1 * SR)].copy()


def fade(x, a=0.004, r=0.05):
    na, nr = max(1, int(a * SR)), max(1, int(r * SR))
    x = x.copy()
    x[:na] *= np.linspace(0, 1, na)
    x[-nr:] *= np.linspace(1, 0, nr) ** 2
    return x


def level(x, rms=LEVEL, peak=0.97):
    x = x - np.mean(x)
    x = x * (rms / (np.sqrt(np.mean(x * x)) + 1e-12))
    m = np.max(np.abs(x))
    return x * (peak / m) if m > peak else x


def save(name, x, src, note, **extra):
    x = np.clip(x, -1, 1)
    data = (x * 32767).astype("<i2").tobytes()
    import struct
    with open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.write(b"RIFF" + struct.pack("<I", 36 + len(data)) + b"WAVEfmt " + struct.pack("<IHHIIHH", 16, 1, 1, SR, SR * 2, 2, 16) + b"data" + struct.pack("<I", len(data)) + data)
    manifest["clips"][name] = dict(seconds=round(len(x) / SR, 3), source=src, how=note, **extra)
    print(f"  {name:22s} {len(x) / SR:5.2f} s  rms {np.sqrt(np.mean(x * x)):.3f}  peak {np.max(np.abs(x)):.2f}  <- {src}: {note}")


def cycle_hz(x, lo=4.5, hi=24.0):
    """Engine cycle frequency (two crank revolutions) from the whitened autocorrelation; rpm = 120 x this."""
    n = len(x)
    X = np.abs(np.fft.rfft(x * np.hanning(n), 2 * n)) ** 2
    f = np.fft.rfftfreq(2 * n, 1 / SR)
    X[(f < 25) | (f > 1200)] = 0
    ac = np.fft.irfft(X / (np.convolve(X, np.ones(301) / 301, "same") + 1e-12))
    l0, l1 = int(SR / hi), int(SR / lo)
    seg = ac[l0:l1]
    best = seg.max()
    first = [k for k in range(1, len(seg) - 1) if seg[k] > seg[k - 1] and seg[k] >= seg[k + 1] and seg[k] > 0.8 * best]
    k = first[0] if first else int(np.argmax(seg))
    # parabolic refinement of the peak
    a, b, c = seg[k - 1], seg[k], seg[k + 1]
    k = k + 0.5 * (a - c) / (a - 2 * b + c + 1e-12)
    return SR / (l0 + k), float(b / ac[0])


def steady_spans(x, tolerance=0.012, min_len=3.5):
    """[(t0, t1, rpm)] where the engine speed stays within `tolerance` of one value, longest first."""
    win, hop = 1.5, 0.25
    pts = []
    for i in range(0, len(x) - int(win * SR), int(hop * SR)):
        fc, q = cycle_hz(x[i:i + int(win * SR)])
        pts.append([i / SR, fc * 120, q])
    # The period finder sometimes locks on to half or double the cycle for a window: its neighbours give it away.
    rpm = np.array([p[1] for p in pts])
    for i in range(len(pts)):
        near = np.median(rpm[max(0, i - 5):i + 6])
        for mult in (2.0, 0.5, 1.5, 3.0, 1 / 3.0):
            if abs(rpm[i] / (near * mult) - 1) < 0.04:
                pts[i][1] = near
    spans, start = [], 0
    for i in range(1, len(pts) + 1):
        ok = i < len(pts) and abs(pts[i][1] / pts[start][1] - 1) < tolerance
        if not ok:
            t0, t1 = pts[start][0], pts[i - 1][0] + win
            good = np.mean([p[2] for p in pts[start:i]])
            if t1 - t0 >= min_len and good > 0.12:
                spans.append((t0, t1, float(np.median([p[1] for p in pts[start:i]]))))
            start = i
    return sorted(spans, key=lambda sp: sp[0] - sp[1])


def make_loop(x, rpm, want=5.0, xf=0.09):
    """A loop a whole number of engine cycles long. The end is cross-faded into the start where the two match best."""
    period = 120.0 / rpm * SR
    n_xf = int(xf * SR)
    usable = len(x) - 2 * n_xf - int(period)
    cycles = max(4, int(min(want * SR, usable) / period))
    s0 = n_xf
    target = s0 + cycles * period
    head = x[s0:s0 + n_xf]
    best, best_e = -2.0, int(target)
    for e in range(int(target - period * 0.5), int(target + period * 0.5)):
        if e + n_xf > len(x):
            break
        tail = x[e:e + n_xf]
        c = float(np.dot(head, tail) / (np.linalg.norm(head) * np.linalg.norm(tail) + 1e-12))
        if c > best:
            best, best_e = c, e
    out = x[s0:best_e].copy()
    w = np.sin(np.linspace(0, np.pi / 2, n_xf)) ** 2
    out[:n_xf] = head * w + x[best_e:best_e + n_xf] * (1 - w)       # what follows the end is what the start grew out of
    return out, cycles, best


def run_through(loop, seconds, speed, gain):
    """Play a loop at a changing speed: how an engine runs down when the fuel is cut."""
    n = int(seconds * SR)
    u = np.arange(n) / n
    pos = np.cumsum(speed(u))
    return np.interp(pos, np.arange(len(loop)), loop, period=len(loop)) * gain(u)


def highpass(x, hz):
    X = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    return np.fft.irfft(X / np.sqrt(1 + (hz / np.maximum(f, 1e-3)) ** 6), len(x))


def main():
    os.makedirs(OUT, exist_ok=True)
    for old in glob.glob(os.path.join(OUT, "*.wav")):
        os.remove(old)

    print("engine loops")
    loops = {}
    for key, name in (("with-trailer", "with-trailer"), ("idle-soft", "idle-soft"), ("idle-loud", "idle-loud"), ("accelerate-01", "accelerate-01")):
        x = source(key)
        if x is None:
            continue
        for t0, t1, rpm in steady_spans(x):
            seg = cut(x, t0 + 0.15, t1 - 0.15)
            fc, q = cycle_hz(seg, rpm / 120 * 0.93, rpm / 120 * 1.07)       # exact speed, searched only near the estimate
            rpm = fc * 120
            if any(abs(rpm / r - 1) < 0.08 for r in loops):
                continue                                             # that speed is already covered
            loop, cycles, match = make_loop(seg, rpm)
            loops[rpm] = level(loop)
            save(f"engine_{int(round(rpm)):04d}", loops[rpm], name, f"{t0:.1f}-{t1:.1f} s, {cycles} engine cycles, loop seam match {match:.2f}", rpm=round(rpm, 1))
    manifest["engine_rpm"] = sorted(round(float(r), 1) for r in loops)

    print("starting")
    sb = source("standby")
    if sb is not None:
        save("starter_engage_1", level(fade(cut(sb, 0.09, 0.19), 0.001, 0.02), 0.12), "standby", "the solenoid clack before cranking")
        crank = cut(sb, 0.17, 0.52)
        n_xf = int(0.05 * SR)
        body = crank[n_xf:-n_xf].copy()
        w = np.sin(np.linspace(0, np.pi / 2, n_xf)) ** 2
        body[:n_xf] = body[:n_xf] * w + crank[-n_xf:] * (1 - w)
        save("starter", level(body, 0.07), "standby", "0.17-0.52 s of cranking, looped (short: a longer cranking recording would be better)")
        save("engine_start_1", level(fade(cut(sb, 0.46, 1.75), 0.03, 0.6), 0.12), "standby", "the engine catching, faded into the running loops")
    for i, (key, t0, t1) in enumerate((("accelerate-01", 0.28, 1.55), ("accelerate-02", 0.20, 1.35)), start=2):
        x = source(key)
        if x is not None:
            save(f"engine_start_{i}", level(fade(cut(x, t0, t1), 0.03, 0.55), 0.12), key, "the engine catching, faded into the running loops")

    print("stopping (the real idle loop, slowed to a stop)")
    if loops:
        idle = loops[min(loops)]
        stop = run_through(idle, 1.5, lambda u: np.clip(1 - u / 0.62, 0, 1) ** 0.8 * 0.95 + 0.02, lambda u: np.clip(1 - u / 0.62, 0, 1) ** 0.6)
        save("engine_stop", level(fade(stop, 0.002, 0.2), 0.10), "idle loop", "run down to a stop over 0.9 s")
        stall = run_through(idle, 1.2, lambda u: np.clip(1 - u / 0.45, 0, 1) ** 1.3 * (0.72 + 0.28 * np.cos(2 * np.pi * 8 * u ** 0.7)) * 0.9 + 0.015,
                            lambda u: np.clip(1 - u / 0.45, 0, 1) ** 0.4)
        save("engine_stall", level(fade(stall, 0.002, 0.2), 0.12), "idle loop", "dragged to a stop in 0.5 s, stroke by stroke")

    print("cab (CC0 recordings)")
    takes = 0
    for key, events, gain in (("fs_399461", ((0.70, 3.60), (10.60, 12.70), (13.30, 15.25), (39.55, 40.90)), 0.07),
                              ("fs_86234", ((0.85, 1.75), (2.95, 4.35), (6.35, 8.00), (9.70, 10.75), (17.00, 18.70)), 0.06)):
        x = source(key)
        if x is None:
            continue
        for t0, t1 in events:
            takes += 1
            save(f"cab_creak_{takes}", level(fade(highpass(cut(x, t0, t1), 90), 0.01, 0.12), gain), key, f"{t0:.2f}-{t1:.2f} s", licence="CC0")
    rt = source("fs_199455")
    if rt is not None:
        seg = highpass(cut(rt, 0.8, 10.6), 260)                       # the loose metal, without the engine hum under it
        n_xf = int(0.25 * SR)
        body = seg[n_xf:-n_xf].copy()
        w = np.sin(np.linspace(0, np.pi / 2, n_xf)) ** 2
        body[:n_xf] = body[:n_xf] * w + seg[-n_xf:] * (1 - w)
        save("cab_rattle", level(body, 0.07), "fs_199455", "0.8-10.6 s looped, high-passed at 260 Hz", licence="CC0")

    print("door")
    dr = source("door")
    if dr is not None:
        e = np.convolve(dr * dr, np.ones(2205) / 2205, mode="same")
        loud = np.nonzero(e > e.max() * 0.004)[0]
        gaps = np.nonzero(np.diff(loud) > 0.3 * SR)[0]
        if len(gaps):
            split = (loud[gaps[-1]] + loud[gaps[-1] + 1]) // 2
            a0, a1 = max(0, loud[0] - 400), loud[gaps[-1]] + 2000
            b0, b1 = loud[gaps[-1] + 1] - 300, min(len(dr), loud[-1] + 6000)
            save("door_open_1", level(fade(dr[a0:a1], 0.002, 0.03), 0.05), "door", f"{a0 / SR:.2f}-{a1 / SR:.2f} s")
            save("door_close_1", level(fade(dr[b0:b1], 0.002, 0.08), 0.12), "door", f"{b0 / SR:.2f}-{b1 / SR:.2f} s")

    json.dump(manifest, open(os.path.join(OUT, "library.json"), "w"), indent=1)
    total = sum(os.path.getsize(p) for p in glob.glob(os.path.join(OUT, "*.wav")))
    print(f"{len(manifest['clips'])} clips, {total / 1e6:.1f} MB -> {os.path.abspath(OUT)}")
    print("engine speeds (rpm):", manifest["engine_rpm"])


if __name__ == "__main__":
    main()
