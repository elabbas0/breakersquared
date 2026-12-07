"""Make the demo's spoken lines with Qwen3-TTS (design/quick-specs/voice-lines-2026-12-07.md).

Run with the Python that has `qwen-tts` installed (not part of the game; see the spec's "The tool"):

    python make_voices.py design  --work <dir> [--device cuda:0]   # 2 takes of each voice's reference line, from its description
    python make_voices.py lines   --work <dir> [--take N] # every line in lines.tsv, cloned from each voice's chosen take
    python make_voices.py finish  --work <dir> --project <repo>   # trim, normalise, check, copy into the project

<dir>/voices/<voice>.<take>.wav are the designed takes; <dir>/raw/<key>.wav the lines as the model wrote them;
<dir>/out/<key>.wav the finished clips. A line already made is not made again: delete its file to redo it.
"""
import argparse
import csv
import os
import shutil
import sys
import time

import numpy as np
import soundfile as sf

HERE = os.path.dirname(os.path.abspath(__file__))

# Each voice: the Voice Design description, and the line its reference take says (its transcript guides the clone).
VOICES = {
    "marta": (
        "Woman in her early fifties, a road dispatcher in a cold northern lake country. Low, slightly husky alto. "
        "Brisk and dry, tired after a long night, steady and warm underneath. Plain English with a faint Nordic lilt. "
        "Talks quickly, like someone with three other calls waiting.",
        "Depot. Yes, I know the road's under water. No, I can't send anyone before six. Put the kettle on and wait for the grader.",
    ),
    "driver_m": (
        "Man in his forties, a truck driver. Mid-low baritone, a little hoarse from the cold. Mutters to himself, "
        "matter-of-fact, dry humour, unhurried. Plain English, faint northern European accent.",
        "Right. Low range, diff lock on, and easy on the throttle. If she sinks here, I'm walking home.",
    ),
    "driver_f": (
        "Woman in her forties, a truck driver. Low, slightly rough voice, a little hoarse from the cold. Mutters to "
        "herself, matter-of-fact, dry humour, unhurried. Plain English, faint northern European accent.",
        "Right. Low range, diff lock on, and easy on the throttle. If she sinks here, I'm walking home.",
    ),
    "eerie": (
        "Old voice of uncertain age, very slow, flat and quiet, close to a whisper. No emotion, as if reading names "
        "off a list from far away.",
        "The lake is quiet tonight. The road is long. And the water is very cold.",
    ),
}

# Where each voice's clips go in the project.
FOLDERS = {"marta": "Marta", "driver_m": "DriverMan", "driver_f": "DriverWoman", "eerie": "0000"}
# Expected pace (characters a second) for the length check.
PACE = {"marta": 15.0, "driver_m": 12.5, "driver_f": 12.5, "eerie": 7.0}

TAKES = 2


def read_lines():
    rows = []
    with open(os.path.join(HERE, "lines.tsv"), encoding="utf-8") as f:
        for row in csv.reader(f, delimiter="\t", quoting=csv.QUOTE_NONE):
            if not row or row[0].startswith("#"):
                continue
            rows.append((row[0], row[1], row[2]))
    return rows


DEVICE = "cpu"


def load(name):
    import torch
    from qwen_tts import Qwen3TTSModel

    t = time.time()
    if DEVICE == "cpu":
        torch.set_num_threads(os.cpu_count() or 8)
        model = Qwen3TTSModel.from_pretrained(name, device_map="cpu", dtype=torch.float32)
    else:  # an NVIDIA GPU, e.g. "cuda:0": half the memory, many times the speed
        model = Qwen3TTSModel.from_pretrained(name, device_map=DEVICE, dtype=torch.bfloat16)
    print(f"loaded {name} in {time.time() - t:.0f}s", flush=True)
    return model


def design(work):
    os.makedirs(os.path.join(work, "voices"), exist_ok=True)
    model = None
    for voice, (description, line) in VOICES.items():
        for take in range(1, TAKES + 1):
            path = os.path.join(work, "voices", f"{voice}.{take}.wav")
            if os.path.exists(path):
                continue
            model = model or load("Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign")
            t = time.time()
            wavs, sr = model.generate_voice_design(text=line, language="English", instruct=description)
            sf.write(path, wavs[0], sr)
            print(f"{voice}.{take}: {len(wavs[0]) / sr:.1f}s audio in {time.time() - t:.0f}s", flush=True)


def lines(work, take):
    os.makedirs(os.path.join(work, "raw"), exist_ok=True)
    model, prompts = None, {}
    todo = [r for r in read_lines() if not os.path.exists(os.path.join(work, "raw", r[0] + ".wav"))]
    print(f"{len(todo)} lines to make", flush=True)
    for i, (key, voice, text) in enumerate(todo, 1):
        model = model or load("Qwen/Qwen3-TTS-12Hz-1.7B-Base")
        ref = os.path.join(work, "voices", f"{voice}.{take.get(voice, 1)}.wav")
        if voice not in prompts:
            prompts[voice] = model.create_voice_clone_prompt(ref_audio=ref, ref_text=VOICES[voice][1])
        t = time.time()
        wavs, sr = model.generate_voice_clone(text=text, language="English", voice_clone_prompt=prompts[voice])
        sf.write(os.path.join(work, "raw", key + ".wav"), wavs[0], sr)
        print(f"[{i}/{len(todo)}] {key}: {len(wavs[0]) / sr:.1f}s audio in {time.time() - t:.0f}s", flush=True)


def finish(work, project):
    """Trim to 60 ms of quiet at each end, peak to -1 dBFS, 16-bit mono; check length and peak; copy into the project."""
    os.makedirs(os.path.join(work, "out"), exist_ok=True)
    problems, total = [], 0.0
    print(f"{'key':28} {'secs':>5} {'want':>5} {'peak':>6} {'raw':>6}")
    for key, voice, text in read_lines():
        raw = os.path.join(work, "raw", key + ".wav")
        if not os.path.exists(raw):
            problems.append(f"{key}: not made")
            continue
        x, sr = sf.read(raw, dtype="float32")
        if x.ndim > 1:
            x = x.mean(axis=1)
        raw_peak = float(np.max(np.abs(x))) if len(x) else 0.0
        # Quiet = below -45 dBFS relative to the line's own peak, in 10 ms windows.
        win = max(1, sr // 100)
        n = len(x) // win
        level = np.sqrt(np.mean(x[: n * win].reshape(n, win) ** 2, axis=1)) if n else np.zeros(0)
        loud = np.nonzero(level > raw_peak * 10 ** (-45 / 20))[0]
        if len(loud) == 0:
            problems.append(f"{key}: silent")
            continue
        pad = int(0.06 * sr)
        a = max(0, loud[0] * win - pad)
        b = min(len(x), (loud[-1] + 1) * win + pad)
        y = x[a:b]
        fade = min(len(y) // 4, int(0.01 * sr))
        if fade > 0:
            ramp = np.linspace(0.0, 1.0, fade, dtype=np.float32)
            y[:fade] *= ramp
            y[-fade:] *= ramp[::-1]
        peak = float(np.max(np.abs(y)))
        y = y * (10 ** (-1 / 20) / peak)
        out = os.path.join(work, "out", key + ".wav")
        sf.write(out, y, sr, subtype="PCM_16")
        secs = len(y) / sr
        total += secs
        spoken = sum(c.isalnum() or c in " ,'" for c in text)
        want = spoken / PACE[voice]
        flag = ""
        if secs > want * 1.8 + 1.0 or secs < want * 0.45:
            flag = "  <-- length"
            problems.append(f"{key}: {secs:.1f}s, expected about {want:.1f}s")
        if raw_peak >= 0.999:
            flag += "  <-- clipped in raw"
            problems.append(f"{key}: the raw take clips")
        print(f"{key:28} {secs:5.1f} {want:5.1f} {20 * np.log10(10 ** (-1 / 20)):6.1f} {20 * np.log10(max(raw_peak, 1e-9)):6.1f}{flag}")
        if project:
            dest = os.path.join(project, "Assets", "_Project", "Audio", "Voice", FOLDERS[voice])
            os.makedirs(dest, exist_ok=True)
            shutil.copyfile(out, os.path.join(dest, key + ".wav"))
    print(f"\n{total:.0f}s of speech in all; {len(problems)} problem(s)")
    for p in problems:
        print("  " + p)
    return 1 if any("not made" in p or "silent" in p for p in problems) else 0


def main():
    p = argparse.ArgumentParser()
    p.add_argument("stage", choices=["design", "lines", "finish"])
    p.add_argument("--work", required=True)
    p.add_argument("--take", action="append", default=[], help="voice=N: which designed take to clone (default 1)")
    p.add_argument("--project", default="")
    p.add_argument("--device", default="cpu", help="cpu, or cuda:0 for an NVIDIA GPU")
    a = p.parse_args()
    global DEVICE
    DEVICE = a.device
    if a.stage == "design":
        design(a.work)
    elif a.stage == "lines":
        lines(a.work, {k: int(v) for k, v in (t.split("=") for t in a.take)})
    else:
        sys.exit(finish(a.work, a.project))


if __name__ == "__main__":
    main()
