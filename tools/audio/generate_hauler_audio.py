"""Synthesise every sound of the hauler (a V8 truck diesel and the truck around it) as mono 16-bit WAV files.

Usage: python generate_hauler_audio.py [out_dir]      (needs numpy only)
Default out_dir: Assets/_Project/Audio/Vehicles/Hauler

Nothing is sampled: the engine is built from its firing events. A 90-degree V8 fires every 90 degrees of crank,
but each bank's exhaust sees an uneven 90/180/270 pattern (order 1-5-4-2-6-3-7-8); that is where the burble comes
from, so the two banks are synthesised separately and merged in the silencer. Every filter runs in the frequency
domain over the whole loop (circular), which makes each loop seamless by construction.

Loops come at five engine speeds, each "off" (closed throttle: mechanical clatter, soft exhaust) and "on" (full
load: hard exhaust pulses, combustion knock, intake). The game cross-fades by speed and load and bends the pitch.
"""
import json
import math
import os
import struct
import sys
import zlib

import numpy as np

SR = 44100
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio", "Vehicles", "Hauler")
ENGINE_RPM = (600, 900, 1300, 1800, 2400)
FIRING = (1, 5, 4, 2, 6, 3, 7, 8)          # cylinders 1-4 right bank, 5-8 left bank
rng = np.random.default_rng(43114)


# ------------------------------------------------------------------------------------------------ helpers
def freqs(n):
    return np.fft.rfftfreq(n, 1.0 / SR)


def shape(x, gain):
    """Circular filter: multiply the spectrum of x by gain(f)."""
    X = np.fft.rfft(x)
    return np.fft.irfft(X * gain(np.maximum(freqs(len(x)), 1e-3)), len(x))


def band(lo, hi, order=2):
    return lambda f: 1.0 / np.sqrt(1.0 + (lo / f) ** (2 * order)) / np.sqrt(1.0 + (f / hi) ** (2 * order))


def peaks(spec, floor=0.0):
    """Sum of resonances [(f0, q, gain)], plus a flat floor."""
    def g(f):
        out = np.full_like(f, floor)
        for f0, q, a in spec:
            out = out + a / np.sqrt(1.0 + (q * (f / f0 - f0 / f)) ** 2)
        return out
    return g


def mul(*gs):
    def g(f):
        out = np.ones_like(f)
        for x in gs:
            out = out * x(f)
        return out
    return g


def noise(n, colour=0.0):
    """White (0), pink (1) or brown (2) noise, periodic over n samples."""
    x = rng.standard_normal(n)
    if colour:
        x = shape(x, lambda f: f ** (-colour / 2.0))
    return x / (np.std(x) + 1e-12)


def impulses(n, times, amps):
    """Fractional-delay impulse train, wrapped around the loop."""
    x = np.zeros(n)
    pos = np.asarray(times) * SR
    i0 = np.floor(pos).astype(int)
    fr = pos - i0
    np.add.at(x, i0 % n, np.asarray(amps) * (1 - fr))
    np.add.at(x, (i0 + 1) % n, np.asarray(amps) * fr)
    return x


def conv(x, kernel):
    """Circular convolution with a short kernel."""
    k = np.zeros(len(x))
    m = min(len(kernel), len(x))
    k[:m] = kernel[:m]
    return np.fft.irfft(np.fft.rfft(x) * np.fft.rfft(k), len(x))


def decay(tau, length=None):
    t = np.arange(int((length or tau * 8) * SR)) / SR
    return np.exp(-t / tau)


def dexp(t1, t2, k):
    """exp(-t/t1) - k exp(-t/t2): a pulse with an undershoot."""
    L = 8 * max(t1, t2)
    return decay(t1, L) - k * decay(t2, L)


def norm(x, rms=0.16, peak=0.95):
    """Set the RMS level; only the tips of the loudest transients are rounded off (soft knee at 60 % of peak)."""
    x = x - np.mean(x)
    x = x * (rms / (np.sqrt(np.mean(x * x)) + 1e-12))
    knee = 0.6 * peak
    a = np.abs(x)
    over = a > knee
    if np.any(over):
        x = np.where(over, np.sign(x) * (knee + (peak - knee) * np.tanh((a - knee) / (peak - knee))), x)
    return x


def fade(x, a=0.004, r=0.02):
    n = len(x)
    na, nr = int(a * SR), int(r * SR)
    env = np.ones(n)
    env[:na] = np.linspace(0, 1, na)
    env[n - nr:] = np.linspace(1, 0, nr) ** 2
    return x * env


# One-shots that are heard again and again come in three takes: the game never plays the same one twice running.
VARIED = {"starter_engage", "air_brake_release", "park_brake_apply", "park_brake_release", "governor_purge", "gear_engage",
          "gear_grind", "suspension_thump", "relay_tick", "relay_tock", "switch_click", "door_open", "door_close"}
# Sounds made outside get a tail: the yard and the truck's own panels answer back.
TAILED = {"air_brake_release", "park_brake_apply", "park_brake_release", "governor_purge", "engine_stall", "engine_stop",
          "engine_start", "door_close", "suspension_thump", "gear_grind"}
TAKES = 3
take = 1


def tail(x, level=0.14, length=0.32):
    """Early reflections and a short diffuse decay after the dry sound."""
    n = len(x) + int(length * SR)
    dry = np.zeros(n)
    dry[:len(x)] = x
    m = int(length * SR)
    ir = rng.standard_normal(m) * np.exp(-np.arange(m) / (0.07 * SR))
    ir[:int(0.012 * SR)] = 0                                   # nothing comes back sooner than the nearest wall
    for d, g in ((0.019, 0.5), (0.031, -0.35), (0.047, 0.3)):  # the ground and the truck's own panels
        ir[int(d * SR)] += g * 8
    wet = shape(conv(dry, ir), band(180, 4200, 1))
    wet *= level * np.std(x) / (np.std(wet[:len(x)]) + 1e-12)
    return dry + wet


def write(name, x, rms=None, peak=0.95):
    x = np.asarray(x, dtype=float)
    if name in VARIED:
        if take > 1:                                            # another take: slightly different size and weight
            r = float(rng.uniform(0.93, 1.07))
            x = np.interp(np.arange(0, len(x) - 1, r), np.arange(len(x)), x)
            tilt = float(rng.uniform(-2.0, 2.0))
            x = shape(x, lambda f: (f / 1000.0) ** (tilt / 20.0 / np.log10(2)) if tilt else np.ones_like(f))
        out_name = f"{name}_{take}"
    elif take > 1:
        return
    else:
        out_name = name
    if name in TAILED:
        x = fade(tail(x), 0.0005, 0.06)
    if rms:
        x = norm(x, rms, peak)
    x = np.clip(x, -1, 1)
    data = (x * 32767).astype("<i2").tobytes()
    path = os.path.join(OUT, out_name + ".wav")
    with open(path, "wb") as f:
        f.write(b"RIFF" + struct.pack("<I", 36 + len(data)) + b"WAVEfmt " + struct.pack("<IHHIIHH", 16, 1, 1, SR, SR * 2, 2, 16) + b"data" + struct.pack("<I", len(data)) + data)
    report.append((out_name, len(x) / SR, float(np.sqrt(np.mean(x * x))), float(np.max(np.abs(x))), float(abs(x[0] - x[-1]))))


report = []


def t_axis(n):
    return np.arange(n) / SR


# ------------------------------------------------------------------------------------------------ engine
CYL_GAIN = 1.0 + rng.uniform(-0.07, 0.07, 8)      # no two cylinders burn alike
CYL_LATE = rng.uniform(-0.25e-3, 0.25e-3, 8)


def engine_events(rpm, cycles, rough):
    """Firing times, strengths and bank (0 right, 1 left) for `cycles` full four-stroke cycles."""
    cyc = 120.0 / rpm
    t, a, bank = [], [], []
    for c in range(cycles):
        cycle_gain = 1.0 + rng.normal(0, 0.035 * rough)          # governor hunting
        for k, cyl in enumerate(FIRING):
            t.append(c * cyc + k * cyc / 8 + CYL_LATE[cyl - 1] + rng.normal(0, 0.00012 * rough))
            a.append(cycle_gain * CYL_GAIN[cyl - 1] * (1.0 + rng.normal(0, 0.06 * rough)))
            bank.append(0 if cyl <= 4 else 1)
    return np.array(t), np.array(a), np.array(bank)


def engine_loop_model(rpm, load, seconds=2.6):
    cyc = 120.0 / rpm
    cycles = max(6, int(round(seconds / cyc)))
    n = int(round(cycles * cyc * SR))
    rough = 1.6 - 0.9 * min(1.0, (rpm - 600) / 1800.0) - 0.3 * load      # idle is the lumpiest
    t, a, bank = engine_events(rpm, cycles, rough)
    rn = rpm / 2400.0

    # Exhaust: one pressure pulse per firing into each manifold, then the pipe and silencer resonances.
    pulse = dexp(0.0045 - 0.0018 * rn, 0.011 - 0.004 * rn, 0.55)    # blow-down, then the suction wave
    ex = np.zeros(n)
    for b, late in ((0, 0.0), (1, 0.0011)):                                    # unequal manifold lengths
        ex += conv(impulses(n, t[bank == b] + late, a[bank == b]), pulse)
    cut = 420 + 900 * load + 500 * rn
    ex = shape(ex, mul(band(28, cut, 2), peaks([(74, 5, 1.6), (148, 6, 1.0), (236, 7, 0.7), (410, 6, 0.35 + 0.4 * load)], 0.55)))
    # tailpipe hiss rides on the gas flow
    flow = conv(impulses(n, t, a), decay(0.010))
    ex += 0.10 * (0.4 + load) * shape(noise(n) * flow / (np.max(flow) + 1e-9), band(500, 3200 + 2500 * load, 1))

    # Combustion knock: the diesel clatter. A noise burst and block ringing at every firing.
    kenv = conv(impulses(n, t + 0.0006, a ** 2), decay(0.0028 + 0.0012 * (1 - rn)))
    kenv /= np.max(kenv) + 1e-9
    knock = shape(noise(n) * kenv, mul(band(700, 5200, 1), peaks([(1150, 6, 1.0), (2350, 7, 0.8), (3900, 5, 0.5)], 0.25)))
    ring = conv(impulses(n, t + 0.0006, a), np.sin(2 * np.pi * 1150 * np.arange(int(0.012 * SR)) / SR) * decay(0.0028, 0.012))
    knock = knock + 0.45 * ring / (np.max(np.abs(ring)) + 1e-9) * np.std(knock) * 3

    # Mechanical: valve train ticks, injection pump, timing gears, fan.
    vt = np.arange(cycles * 16) * cyc / 16 + 0.0013 + rng.normal(0, 0.0002, cycles * 16)
    ticks = conv(impulses(n, vt, 1 + rng.normal(0, 0.25, len(vt))), decay(0.0009))
    ticks = shape(noise(n) * ticks / (np.max(ticks) + 1e-9), band(2200, 7500, 1))
    tt = t_axis(n)
    gear_f = rpm / 60.0 * 37
    wob = 1 + 0.004 * np.sin(2 * np.pi * (rpm / 60.0) * tt)
    whine = np.sin(2 * np.pi * np.cumsum(gear_f * wob) / SR) + 0.4 * np.sin(2 * np.pi * np.cumsum(2 * gear_f * wob) / SR + 1.0)
    # (whole number of cycles per loop keeps both tones periodic: gear_f * loop length is an integer)
    fan = shape(noise(n, 1), band(180, 1700, 1)) * (1 + 0.35 * np.sin(2 * np.pi * rpm / 60.0 * 12 * tt))

    # Intake roar under load.
    intake = shape(noise(n, 1) * (0.5 + flow / (np.max(flow) + 1e-9)), mul(band(90, 900, 1), peaks([(310, 4, 1.0)], 0.4)))

    ex_g = 0.38 + 0.95 * load
    mix = (ex_g * norm(ex, 0.2, 9)
           + (0.20 + 0.34 * load) * (0.6 + 0.4 * (1 - rn)) * norm(knock, 0.2, 9)
           + (0.16 - 0.06 * load) * norm(ticks, 0.2, 9)
           + 0.022 * (0.3 + rn) * whine
           + 0.30 * rn ** 2 * norm(fan, 0.2, 9)
           + 0.22 * load * (0.4 + rn) * norm(intake, 0.2, 9))
    # the block and cab floor: a little body
    mix = shape(mix, mul(band(24, 9000, 1), peaks([(95, 3, 0.35), (190, 3, 0.25)], 1.0)))
    return mix


# ------------------------------------------------------------------------------------------------ measured engine
PROFILE = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "hauler_profile.json")))
GRID = np.array(PROFILE["grid_hz"])


def grid_gain(db):
    """Envelope stored on GRID (dB, power density) -> amplitude gain function of frequency."""
    db = np.asarray(db, dtype=float)
    return lambda f: 10 ** (np.interp(np.log(np.clip(f, GRID[0], GRID[-1])), np.log(GRID), db) / 20.0)


def measure(x, smooth_oct=0.5):
    n = len(x)
    X = np.abs(np.fft.rfft(x * np.hanning(n))) ** 2
    f = freqs(n)
    out = []
    for g in GRID:
        m = (f >= g * 2 ** (-smooth_oct / 2)) & (f < g * 2 ** (smooth_oct / 2))
        out.append(X[m].mean() if m.any() else 1e-20)
    out = 10 * np.log10(np.array(out) + 1e-20)
    return out - out.max()


def match(x, target_db, strength=1.0, limit=20.0, lo=0.0):
    """Matching EQ: bend the long-term spectrum of x towards a measured envelope (above `lo` Hz)."""
    d = np.clip((np.asarray(target_db) - measure(x)) * strength, -limit, limit)
    d = d - np.mean(d)
    d = np.where(GRID < lo, 0.0, d)
    return shape(x, grid_gain(d))


def model_phases(count):
    """Phase of every engine order from the firing-order model: the measured spectrum says how loud each order is,
    the model says where in the cycle its energy arrives (pulses, not a hum)."""
    n = 4096
    cyc = n / SR
    x = np.zeros(n)
    pulse = dexp(0.004 * cyc / 0.15, 0.011 * cyc / 0.15, 0.55)
    for k, cyl in enumerate(FIRING):
        late = 0.0011 if cyl > 4 else 0.0
        x += CYL_GAIN[cyl - 1] * conv(impulses(n, [k * cyc / 8 + CYL_LATE[cyl - 1] * cyc / 0.15 + late * cyc / 0.15], [1.0]), pulse)
    return np.angle(np.fft.rfft(x))[1:count + 1]


def engine_loop(rpm, load, seconds=2.6):
    """One seamless loop at a steady speed. Harmonic part: every order of the engine cycle at its measured strength.
    Noise part: the measured spectrum, pulsing through the cycle band by band as the measured engine does."""
    idle = PROFILE["idle"]
    cyc = 120.0 / rpm
    cycles = max(6, int(round(seconds / cyc)))
    n = int(round(cycles * cyc * SR))
    fc = SR * cycles / n
    rn = float(np.clip((rpm - idle["rpm"]) / (2050.0 - idle["rpm"]), 0.0, 1.25))
    bright = float(np.clip(0.55 * load + 0.45 * rn, 0.0, 1.0))
    tt = t_axis(n)

    # ---- harmonic part
    odb = np.array(idle["orders_db"], dtype=float)
    k = np.arange(1, len(odb) + 1)
    f_k, f_idle = k * fc, k * idle["cycle_hz"]
    a_db = odb - 3.0 * np.log2(f_k / f_idle)                                 # the source rolls off: orders weaken as they climb
    a_db += load * np.clip(3.5 * np.log2(np.maximum(f_k, 150.0) / 150.0), 0, 12)   # load hardens the pulses
    a_db -= np.where(k % 8 == 0, 0.0, np.where(k % 4 == 0, 2.0, 5.0)) * rn   # the burble smooths out with speed
    a_db += np.where(k % 8 == 0, 3.0 * load, 0.0)
    a_db = np.where(f_k > 1800.0, -120.0, a_db)
    ph = model_phases(len(odb))
    X = np.zeros(n // 2 + 1, dtype=complex)
    X[k * cycles] = 10 ** (a_db / 20.0) * np.exp(1j * ph)
    harm = np.fft.irfft(X, n)
    # the governor hunts: speed wanders a fraction of a percent, so no order is a pure tone
    dev = (0.0045 - 0.002 * rn) * (1.0 - 0.4 * load)
    T = n / SR
    wander = dev * T / (2 * np.pi) * (np.sin(2 * np.pi * tt / T + 0.7) + 0.5 * np.sin(2 * np.pi * 3 * tt / T + 2.1) + 0.3 * np.sin(2 * np.pi * 7 * tt / T))
    harm = np.interp((tt + wander) * SR, np.arange(n), harm, period=n)
    slow = shape(rng.standard_normal(n), lambda f: (f < 4.0).astype(float))
    harm *= 1.0 + 0.12 * slow / (np.max(np.abs(slow)) + 1e-9)

    # ---- noise part
    env_db = (1 - bright) * np.array(idle["envelope_db"]) + bright * np.array(PROFILE["load"]["envelope_db"])
    env_db = env_db + np.where(GRID < 80, -6.0 * np.log2(80.0 / GRID), 0.0)   # the recording's wind rumble is not the engine
    base = shape(rng.standard_normal(n), grid_gain(env_db))
    Xn = np.fft.rfft(base)
    f = freqs(n)
    mod = np.array(idle["modulation"], dtype=float)
    depth = 1.15 - 0.45 * min(1.0, rn)                                        # firing strokes blur together with speed
    out = np.zeros(n)
    covered = np.zeros(len(f), dtype=bool)
    phase_bin = (tt / (n / SR / cycles)) % 1.0 * mod.shape[1]
    cyc_gain = np.repeat(1.0 + rng.normal(0, 0.08, cycles), int(np.ceil(n / cycles)))[:n]
    for b, (lo, hi) in enumerate(PROFILE["mod_bands_hz"]):
        m = (f >= lo) & (f < hi)
        covered |= m
        part = np.fft.irfft(np.where(m, Xn, 0), n)
        prof = np.interp(phase_bin, np.arange(mod.shape[1] + 1), np.append(mod[b], mod[b][0]))
        out += part * np.clip(1.0 + depth * (prof - 1.0), 0.05, None) * cyc_gain
    out += np.fft.irfft(np.where(covered, 0, Xn), n)

    nh = 10 ** ((idle["noise_to_harmonic_db"] + 2.5 + 3.0 * bright) / 20.0)
    mix = harm / (np.std(harm) + 1e-12) + nh * out / (np.std(out) + 1e-12)
    return shape(mix, band(24, 15000, 2))


def run_through(loop, seconds, speed, level):
    """Play an engine loop at a changing speed: speed(u) and level(u) are functions of u = 0..1 through the clip."""
    n = int(seconds * SR)
    u = np.arange(n) / n
    pos = np.cumsum(speed(u))
    return np.interp(pos, np.arange(len(loop)), loop, period=len(loop)) * level(u)


def tone_noise(n, partials, q=45):
    """Whines and whistles as narrow bands of noise rather than pure tones: no machine holds a perfect pitch."""
    return shape(rng.standard_normal(n), peaks([(f, q, g) for f, g in partials], 0.0))


def crank_loop(rpm=150.0, cycles=3):
    """Starter turning the engine over: gear-reduction whine that bogs on every compression stroke."""
    cyc = 120.0 / rpm
    n = int(round(cycles * cyc * SR))
    tt = t_axis(n)
    comp = 0.5 - 0.5 * np.cos(2 * np.pi * 8 / cyc * tt)               # 8 compressions per cycle
    slow = 1 - 0.14 * comp ** 2
    f0 = 520.0
    ph = 2 * np.pi * np.cumsum(f0 * slow) / SR
    ph = ph * (round(ph[-1] / (2 * np.pi)) / (ph[-1] / (2 * np.pi)))   # whole number of periods
    motor = sum(np.sin(ph * h + h) / h ** 0.9 for h in range(1, 9))
    motor = shape(motor, band(300, 4200, 1)) * (0.8 + 0.3 * comp)
    brush = shape(noise(n), band(1500, 6500, 1)) * (0.6 + 0.6 * comp)
    ct = np.arange(cycles * 8) * cyc / 8 + cyc / 16
    chuff = conv(impulses(n, ct, 1 + rng.normal(0, 0.1, len(ct))), dexp(0.022, 0.05, 0.6))
    chuff = shape(chuff, mul(band(35, 420, 2), peaks([(80, 4, 1.2), (160, 5, 0.7)], 0.5)))
    puff = shape(noise(n, 1), band(200, 1800, 1)) * comp ** 3
    return 0.55 * norm(motor, 0.2, 9) + 0.16 * norm(brush, 0.2, 9) + 0.75 * norm(chuff, 0.2, 9) + 0.18 * norm(puff, 0.2, 9)


def thumps(times, amps, n, f_lo=38, f_hi=260, tau=0.03):
    x = conv(impulses(n, times, amps), dexp(tau, tau * 2.4, 0.5))
    return shape(x, mul(band(f_lo, f_hi, 2), peaks([(70, 4, 1.2), (150, 5, 0.7)], 0.5)))


def rundown(first_gap, growth, count, shudder, length):
    """A few last firings, each later than the one before, then the engine rocks on its mounts and stops."""
    n = int(length * SR)
    ts, t, g = [], 0.03, first_gap
    for _ in range(count):
        ts.append(t)
        t += g
        g *= growth
    amps = np.linspace(1.0, 0.45, count) * (1 + rng.normal(0, 0.12, count))
    x = norm(thumps(ts, amps, n), 0.2, 9)
    kenv = conv(impulses(n, ts, amps), decay(0.004))
    x += 0.5 * norm(shape(noise(n) * kenv, band(800, 4500, 1)), 0.2, 9) * 0.6
    tt = t_axis(n)
    t0 = ts[-1] + 0.05
    rock = np.where(tt > t0, np.sin(2 * np.pi * 7.5 * (tt - t0)) * np.exp(-(tt - t0) / 0.16), 0.0)
    x += shudder * shape(noise(n, 1) * np.abs(rock) + 2.0 * rock * np.sin(2 * np.pi * 46 * tt), band(30, 700, 1)) * 0.4
    rattle_t = t0 + np.cumsum(rng.uniform(0.012, 0.05, 14))
    rattle_t = rattle_t[rattle_t < length - 0.05]
    r = conv(impulses(n, rattle_t, np.linspace(1, 0.1, len(rattle_t))), decay(0.002))
    x += shudder * 0.25 * norm(shape(noise(n) * r / (np.max(r) + 1e-9), band(1500, 7000, 1)), 0.2, 9) * 0.5
    return fade(x, 0.002, 0.08)


# ------------------------------------------------------------------------------------------------ air
def hiss(length, attack, tau, lo=1400, hi=9000, tone=None, level=1.0, tail=0.0):
    n = int(length * SR)
    tt = t_axis(n)
    env = np.minimum(1, tt / attack) * (np.exp(-tt / tau) + tail)
    x = shape(noise(n), mul(band(lo, hi, 1), peaks([(tone or 3400, 3, 0.8)], 0.7))) * env
    x += 0.35 * shape(noise(n, 1), band(150, 900, 1)) * np.minimum(1, tt / attack) * np.exp(-tt / (tau * 0.4))   # the valve body thumps
    return fade(x * level, 0.001, 0.05)


def click(length=0.06, f=2200, tau=0.004, low=0.5, body=180):
    n = int(length * SR)
    tt = t_axis(n)
    x = np.sin(2 * np.pi * f * tt) * np.exp(-tt / tau) + 0.6 * np.sin(2 * np.pi * f * 2.37 * tt + 1) * np.exp(-tt / (tau * 0.6))
    x += low * np.sin(2 * np.pi * body * tt) * np.exp(-tt / (tau * 4))
    x += 0.5 * shape(noise(n), band(1800, 9000, 1)) * np.exp(-tt / (tau * 0.5))
    return fade(x, 0.0003, 0.01)


def metal_hits(n, times, amps, modes):
    x = np.zeros(n)
    for f0, tau, g in modes:
        k = np.sin(2 * np.pi * f0 * np.arange(int(tau * 7 * SR)) / SR) * decay(tau, tau * 7)
        x += g * conv(impulses(n, times, amps), k)
    return x


# ------------------------------------------------------------------------------------------------ build all
def main():
    os.makedirs(OUT, exist_ok=True)

    for rpm in ENGINE_RPM:
        write(f"engine_off_{rpm}", engine_loop(rpm, 0.0), 0.11)
        write(f"engine_on_{rpm}", engine_loop(rpm, 1.0), 0.14)

    write("starter", match(crank_loop(), PROFILE["starter"]["envelope_db"], 0.75, lo=70), 0.17)
    # solenoid throws the pinion into the ring gear
    n = int(0.22 * SR)
    eng = np.zeros(n)
    eng[:len(click())] += click(f=1700, low=1.2, body=120)
    eng += 0.5 * metal_hits(n, [0.012], [1.0], [(880, 0.02, 1), (2150, 0.012, 0.7), (3900, 0.006, 0.5)])
    write("starter_engage", fade(eng), 0.14)

    # First fires: uneven coughs before the governor catches.
    n = int(1.1 * SR)
    ts = np.array([0.02, 0.10, 0.165, 0.26, 0.31, 0.37, 0.42, 0.465, 0.505, 0.54])
    cough = norm(thumps(ts, np.array([0.7, 1.0, 0.6, 1.1, 0.9, 1.0, 0.9, 0.8, 0.7, 0.6]), n, 35, 420, 0.02), 0.2, 9)
    env = conv(impulses(n, ts, np.ones(len(ts))), decay(0.03))
    cough += 0.5 * norm(shape(noise(n, 1) * env, band(200, 2600, 1)), 0.2, 9)
    catch = run_through(engine_loop(700, 0.8, 3.0), 1.1, lambda u: 0.22 + 0.95 * np.minimum(1, u / 0.55) ** 1.5 - 0.12 * np.clip((u - 0.6) / 0.4, 0, 1),
                        lambda u: np.minimum(1, u / 0.25) * (1 - 0.55 * np.clip((u - 0.55) / 0.45, 0, 1)))
    start = 0.8 * norm(catch, 0.2, 9) + 0.5 * norm(match(cough * np.exp(-t_axis(n) / 0.45), PROFILE["idle"]["envelope_db"], 0.6), 0.2, 9)
    write("engine_start", fade(start, 0.002, 0.25), 0.17)

    idle_loop = engine_loop(700, 0.0, 3.0)
    n = int(1.5 * SR)
    down = run_through(idle_loop, 1.5, lambda u: np.clip(1 - u / 0.62, 0.0, 1) ** 0.8 * 0.9 + 0.02, lambda u: np.clip(1 - u / 0.62, 0, 1) ** 0.6)
    stop = 0.9 * norm(down, 0.2, 9) + 0.45 * norm(match(rundown(0.075, 1.22, 7, 0.8, 1.5), PROFILE["idle"]["envelope_db"], 0.5), 0.2, 9)
    write("engine_stop", fade(stop, 0.002, 0.1), 0.15)
    lug = engine_loop(600, 1.0, 3.0)
    n = int(1.4 * SR)
    # a stall is not a smooth run-down: the crank is dragged from stroke to stroke, slower each time
    down = run_through(lug, 1.4, lambda u: np.clip(1 - u / 0.5, 0, 1) ** 1.3 * (0.75 + 0.25 * np.cos(2 * np.pi * 9 * u ** 0.7)) + 0.015,
                       lambda u: np.clip(1 - u / 0.5, 0, 1) ** 0.4)
    stall = norm(down, 0.2, 9) + 0.7 * norm(match(rundown(0.10, 1.38, 5, 1.6, 1.4), PROFILE["idle"]["envelope_db"], 0.5), 0.2, 9)
    write("engine_stall", fade(stall, 0.002, 0.1), 0.19)

    write("air_brake_release", hiss(0.55, 0.004, 0.11), 0.10)
    write("park_brake_apply", hiss(1.1, 0.006, 0.26, lo=900, tone=2600), 0.13)
    write("park_brake_release", hiss(0.42, 0.004, 0.07, tone=4200), 0.09)
    purge = hiss(0.5, 0.002, 0.055, lo=1800, tone=5200)
    k = click(f=1300, low=1.0, body=140)
    purge[int(0.19 * SR):int(0.19 * SR) + len(k)] += 0.9 * k * np.max(np.abs(purge))
    write("governor_purge", purge, 0.10)
    n = int(2.0 * SR)
    write("ctis_hiss", shape(noise(n), mul(band(1800, 10000, 1), peaks([(4300, 4, 1.0)], 0.6))) * (1 + 0.1 * np.sin(2 * np.pi * 3 * t_axis(n))), 0.07)

    # Turbocharger: a narrow whistle with air rushing around it. The game bends its pitch with boost.
    n = int(2.0 * SR)
    tt = t_axis(n)
    wh = norm(tone_noise(n, ((3000, 1.0), (6000, 0.3), (4500, 0.15)), 60), 1.0, 9)
    write("turbo", wh + 0.8 * norm(shape(noise(n), mul(band(1200, 9000, 1), peaks([(3000, 5, 1.0)], 0.3))), 1.0, 9), 0.06)

    # Gearbox: straight-cut whine (pitch follows road speed), the clunk of a gear going home, and a missed shift.
    n = int(2.0 * SR)
    tt = t_axis(n)
    tw = norm(tone_noise(n, ((420, 1.0), (840, 0.6), (1260, 0.35), (630, 0.3), (1680, 0.2)), 35), 1.0, 9)
    write("gear_whine", tw + 0.8 * norm(shape(noise(n, 1), band(200, 2600, 1)), 1.0, 9), 0.08)
    n = int(0.3 * SR)
    clunk = thumps([0.004, 0.05], [1.0, 0.55], n, 60, 500, 0.012) * 3 + metal_hits(n, [0.004, 0.05], [1.0, 0.6], [(640, 0.02, 1), (1480, 0.012, 0.7), (2900, 0.006, 0.4)])
    write("gear_engage", fade(clunk), 0.13)
    n = int(0.55 * SR)
    gt = np.cumsum(rng.uniform(0.006, 0.011, 70))
    gt = gt[gt < 0.5]
    grind = metal_hits(n, gt, 1 + rng.normal(0, 0.3, len(gt)), [(1250, 0.004, 1), (2700, 0.003, 0.9), (4100, 0.002, 0.6)])
    write("gear_grind", fade(grind * np.exp(-t_axis(n) / 0.3), 0.002, 0.05), 0.15)

    # Cab on its mounts: rubber groans and stick-slip squeaks, and loose things rattling.
    n = int(5.0 * SR)
    tt = t_axis(n)
    creak = np.zeros(n)
    for _ in range(11):
        t0, dur = rng.uniform(0, 5.0), rng.uniform(0.12, 0.5)
        f0, f1 = rng.uniform(180, 520), rng.uniform(0.75, 1.35)
        m = int(dur * SR)
        u = np.arange(m) / m
        ph = 2 * np.pi * np.cumsum(f0 * (1 + (f1 - 1) * u)) / SR
        stick = 0.5 + 0.5 * np.sign(np.sin(2 * np.pi * rng.uniform(28, 70) * u * dur))          # stick-slip chatter
        seg = (np.sin(ph) + 0.5 * np.sin(2.01 * ph) + 0.3 * np.sin(3.02 * ph)) * np.sin(np.pi * u) ** 2 * (0.4 + 0.6 * stick) * rng.uniform(0.4, 1.0)
        idx = (int(t0 * SR) + np.arange(m)) % n
        np.add.at(creak, idx, seg)
    creak = shape(creak, band(150, 3800, 1)) + 0.25 * norm(shape(noise(n, 2), band(40, 260, 1)), np.std(creak) + 1e-9, 9) * (0.5 + 0.5 * np.sin(2 * np.pi * 0.4 * tt))
    write("cab_creak", creak, 0.09)
    n = int(3.0 * SR)
    rt = np.sort(rng.uniform(0, 3.0, 150))
    rattle = metal_hits(n, rt, rng.uniform(0.2, 1.0, len(rt)) ** 2, [(1900, 0.004, 1), (3300, 0.003, 0.8), (5200, 0.002, 0.6), (760, 0.008, 0.5)])
    rattle += 0.6 * conv(impulses(n, rt[::3], rng.uniform(0.3, 1, len(rt[::3]))), np.sin(2 * np.pi * 240 * np.arange(int(0.03 * SR)) / SR) * decay(0.006, 0.03))
    write("cab_rattle", match(rattle, PROFILE["chain"]["envelope_db"], 0.8, lo=900), 0.08)
    n = int(0.45 * SR)
    th = thumps([0.005], [1.0], n, 30, 220, 0.035) * 4 + 0.3 * metal_hits(n, [0.012, 0.03], [1, 0.5], [(520, 0.03, 1), (1300, 0.012, 0.5)])
    write("suspension_thump", fade(th, 0.001, 0.1), 0.15)

    # Tyres.
    n = int(3.0 * SR)
    tt = t_axis(n)
    lug = 1 + 0.35 * np.sin(2 * np.pi * 21 * tt) + 0.2 * np.sin(2 * np.pi * 42 * tt + 1)      # tread blocks slapping down
    roll = shape(noise(n, 1), mul(band(45, 900, 1), peaks([(170, 3, 0.8)], 0.7))) * lug
    grit_t = np.sort(rng.uniform(0, 3.0, 420))
    grit = conv(impulses(n, grit_t, rng.uniform(0.1, 1, len(grit_t)) ** 3), decay(0.0015))
    roll = norm(roll, 0.2, 9) + 0.45 * norm(shape(noise(n) * grit / (np.max(grit) + 1e-9), band(1500, 8000, 1)), 0.2, 9)
    write("tyre_roll", roll, 0.11)
    n = int(4.0 * SR)
    sq_t = np.sort(rng.uniform(0, 4.0, 46))
    env = conv(impulses(n, sq_t, rng.uniform(0.3, 1, len(sq_t))), np.sin(np.pi * np.arange(int(0.16 * SR)) / int(0.16 * SR)) ** 2)
    mud = shape(noise(n, 1), mul(band(120, 2400, 1), peaks([(380, 3, 1.0), (900, 4, 0.6)], 0.4))) * (0.25 + env / (np.max(env) + 1e-9))
    pop_t = np.sort(rng.uniform(0, 4.0, 90))
    pops = np.zeros(n)
    for t0 in pop_t:                                                    # air bubbles sucking out from under the tread
        m = int(rng.uniform(0.012, 0.04) * SR)
        u = np.arange(m) / m
        f0 = rng.uniform(260, 900)
        seg = np.sin(2 * np.pi * np.cumsum(f0 * (1 + 1.2 * u)) / SR) * np.sin(np.pi * u) ** 2 * rng.uniform(0.3, 1)
        np.add.at(pops, (int(t0 * SR) + np.arange(m)) % n, seg)
    write("tyre_mud", norm(mud, 0.2, 9) + 0.5 * norm(pops, 0.2, 9), 0.11)
    n = int(2.5 * SR)
    sk_t = np.sort(rng.uniform(0, 2.5, 900))
    sk = conv(impulses(n, sk_t, rng.uniform(0.1, 1, len(sk_t)) ** 2), decay(0.002))
    skid = shape(noise(n) * (0.3 + sk / (np.max(sk) + 1e-9)), mul(band(350, 7000, 1), peaks([(1300, 2, 0.8)], 0.6)))
    write("tyre_scrub", skid, 0.11)

    n = int(4.0 * SR)
    tt = t_axis(n)
    wind = shape(noise(n, 2), band(40, 1100, 1)) * (1 + 0.25 * np.sin(2 * np.pi * 0.25 * tt) + 0.15 * np.sin(2 * np.pi * 0.75 * tt + 1))
    write("wind", wind + 0.2 * norm(shape(noise(n), band(1800, 6000, 1)), np.std(wind), 9), 0.10)

    # Cab electrics.
    write("relay_tick", click(f=2600, tau=0.003, low=0.7, body=320), 0.07)
    write("relay_tock", click(f=1850, tau=0.0035, low=0.9, body=240), 0.07)
    write("switch_click", click(f=3300, tau=0.002, low=0.4, body=420), 0.06)
    n = int(1.4 * SR)                                                    # one full sweep there and back
    tt = t_axis(n)
    sweep = np.abs(np.sin(np.pi * tt / 1.4 * 2))
    wm = sum(np.sin(2 * np.pi * 96 * h * tt) / h for h in range(1, 7)) * (0.5 + 0.5 * sweep)
    wm = norm(shape(wm, band(150, 2600, 1)), 0.2, 9) + 0.5 * norm(shape(noise(n, 1), band(600, 3500, 1)) * sweep, 0.2, 9)
    for t0 in (0.0, 0.7):                                                # the blade flips over at each end
        k = click(f=700, tau=0.01, low=1.2, body=160)
        idx = (int(t0 * SR) + np.arange(len(k))) % n
        np.add.at(wm, idx, 0.35 * k)
    write("wiper", wm, 0.05)
    n = int(1.0 * SR)
    tt = t_axis(n)
    buzz = np.sign(np.sin(2 * np.pi * 420 * tt)) * (0.6 + 0.4 * np.sign(np.sin(2 * np.pi * 105 * tt)))
    write("air_buzzer", shape(buzz, mul(band(350, 5200, 1), peaks([(2300, 4, 1.2)], 0.4))), 0.06)

    # Cab door: handle, hinge, then a heavy pressed-steel slam.
    n = int(0.5 * SR)
    op = np.zeros(n)
    k = click(f=1500, tau=0.006, low=1.0, body=210)
    op[int(0.01 * SR):int(0.01 * SR) + len(k)] += k
    op += 0.6 * metal_hits(n, [0.06], [1.0], [(430, 0.05, 1), (1120, 0.02, 0.5)])
    hinge = np.sin(2 * np.pi * np.cumsum(np.linspace(310, 420, n)) / SR) * np.where((t_axis(n) > 0.12) & (t_axis(n) < 0.42), np.sin(np.pi * (t_axis(n) - 0.12) / 0.3) ** 2, 0)
    write("door_open", fade(match(op + 0.12 * hinge, PROFILE["door_open"]["envelope_db"], 0.8)), 0.09)
    n = int(0.7 * SR)
    sl = thumps([0.01], [1.0], n, 35, 300, 0.04) * 5 + metal_hits(n, [0.01, 0.035], [1, 0.4], [(260, 0.07, 1), (610, 0.04, 0.8), (1450, 0.02, 0.5), (3100, 0.008, 0.3)])
    rt = 0.02 + np.cumsum(rng.uniform(0.01, 0.03, 9))
    sl += 0.3 * metal_hits(n, rt, np.linspace(1, 0.1, 9), [(2100, 0.004, 1), (3900, 0.003, 0.6)])
    write("door_close", fade(match(sl, PROFILE["door_close"]["envelope_db"], 0.8), 0.001, 0.15), 0.17)

def summary():
    print(f"{'file':24s} {'sec':>5s} {'rms':>6s} {'peak':>6s} {'seam':>7s}")
    for name, sec, rms, peak, seam in report:
        print(f"{name:24s} {sec:5.2f} {rms:6.3f} {peak:6.3f} {seam:7.4f}")
    print(f"{len(report)} files, {sum(r[1] for r in report):.1f} s, {sum(os.path.getsize(os.path.join(OUT, r[0] + '.wav')) for r in report) / 1e6:.1f} MB -> {os.path.abspath(OUT)}")


def write_png(path, rgba):
    h, w, _ = rgba.shape
    raw = b"".join(b"\x00" + rgba[y].astype(np.uint8).tobytes() for y in range(h))

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def smoke_texture(path, n=128):
    """Soft, lumpy white puff with alpha, for the exhaust plume billboards."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    y, x = np.mgrid[0:n, 0:n]
    u, v = (x + 0.5) / n * 2 - 1, (y + 0.5) / n * 2 - 1
    r = np.sqrt(u * u + v * v)
    lumps = np.zeros((n, n))
    for octave, amp in ((3, 0.5), (6, 0.3), (12, 0.2)):          # periodic value noise, bilinear
        g = rng.random((octave + 1, octave + 1))
        fx, fy = (x / n) * octave, (y / n) * octave
        x0, y0 = np.floor(fx).astype(int), np.floor(fy).astype(int)
        tx, ty = fx - x0, fy - y0
        tx, ty = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty)
        lumps += amp * ((g[y0, x0] * (1 - tx) + g[y0, x0 + 1] * tx) * (1 - ty) + (g[y0 + 1, x0] * (1 - tx) + g[y0 + 1, x0 + 1] * tx) * ty)
    edge = np.clip(1 - r / (0.72 + 0.28 * lumps), 0, 1)
    alpha = np.clip(edge ** 1.4 * (0.55 + 0.75 * lumps), 0, 1)
    alpha *= np.clip((1 - np.maximum(np.abs(u), np.abs(v))) / 0.08, 0, 1)     # nothing touches the border
    shade = 0.80 + 0.20 * lumps
    rgba = np.dstack([shade * 255, shade * 255, shade * 255, alpha * 255])
    write_png(path, np.clip(rgba, 0, 255))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for old in os.listdir(OUT):
        if old.endswith(".wav"):
            os.remove(os.path.join(OUT, old))
    for take in range(1, TAKES + 1):
        main()
    smoke_texture(os.path.join(OUT, "..", "..", "..", "Art", "Effects", "smoke_puff.png"))
    summary()
