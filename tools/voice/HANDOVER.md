# Voice lines: hand-over (2026-12-07)

For the next session (Claude or a person) picking up the demo's spoken lines on another PC.
Spec: `design/quick-specs/voice-lines-2026-12-07.md` (approved). Polish rows: `design/polish-list.md`, 2026-12-07 voice section.

## Where it stands

**Done and committed**
- **The game side** compiles (`offunity.pl`: 0 errors). It has not been played with clips yet.
  - `Assets/_Project/Scripts/Vehicle/Runtime/Game/VoiceLines.cs`: the voice table (a ScriptableObject loaded from
    `Resources/Voice/VoiceLines`), and `DriverVoice`, which plays the player's own lines with their subtitle.
  - `Phone.cs`: every call line has a key. A recorded clip plays through a phone band (high-pass and low-pass filters on
    an `Earpiece` child); with no clip the line babbles as before. Marta's "what's next" lines come from
    `DialogueLines.Dial(next)`.
  - Every driver line now goes through `DriverVoice.Say(key, english, seconds)` or `SayOneOf`, in `KeyBoard`,
    `PlayerRig`, `PlayerNeeds`, `StoryDirector` (the stakes) and `HaulerDriverInput` (held back).
  - The settings' Audio tab has YOUR VOICE: MAN / WOMAN (`GameSettings.DriverVoice`, PlayerPrefs `settings.driver_voice`).
    The woman's clips are `<key>.f`.
  - `Assets/_Project/Scripts/Editor/VoiceLinesBuilder.cs`: the batch method `Breaker.EditorTools.VoiceLinesBuilder.Build`
    builds the table from `Assets/_Project/Audio/Voice/**` (key = file name) and sets the import settings (mono, Vorbis 0.5).
- **`tools/voice/lines.tsv`**: all 99 lines (key, voice, text as spoken). **`tools/voice/make_voices.py`**: the
  generator (design → lines → finish).
- **`tools/voice/takes/`**: the four voice takes made so far, `marta.1`, `marta.2`, `driver_m.1`, `driver_m.2`. The
  user has not picked any yet. Voice Design invents a slightly different person every run, so these exact voices can't
  be made again: keep them if one is liked.

**Not done**
1. Takes for `driver_f` and `eerie` (the 0000 voice).
2. The user picks one take per voice.
3. Generate the 99 lines, finish them, copy them into the project.
4. Build the table, build the demo, run it, and check the log.
5. Mark the polish rows done.

Until there are clips the game runs exactly as before: no table, so every line shows its subtitle, the phone babbles,
and the driver is silent.

## Rules from the user (keep them)

- Never open the Unity editor. Batch mode (`-batchmode -quit -executeMethod …`) and running the built player are fine.
- Spec first, build to it, keep evidence in `production/qa/evidence/`.
- Ask before every download, naming what it is and how big.
- Commit only when asked, as `elabbas0 <arkanabak09@gmail.com>` with no co-author line. Never commit `.claude/` or
  `production/`.
- Never name other games or any third-party sound mod in code, docs or commits.
- UI text goes through `MenuUi.T` keys with English fallbacks. Spoken lines do this through `VoiceLines.Words(key, english)`.
- Other sessions may share the checkout: don't build while `Unity.exe` or `build/Demo/breaker2.exe` is running.

## Steps on the new PC

Keep the Qwen3-TTS setup **outside the repo**, in a folder of its own (`<tts>` below).

1. **Python 3.12 and the packages.** If the official installer fails, the NuGet package `python` 3.12.10 from nuget.org
   unzips to a working Python. On this PC the MSI failed with error 0x80070003.
   ```
   <python> -m venv <tts>/venv
   <tts>/venv/Scripts/python -m pip install torch torchaudio --index-url https://download.pytorch.org/whl/cu128   # NVIDIA GPU
   #   or, with no NVIDIA GPU:                       --index-url https://download.pytorch.org/whl/cpu
   <tts>/venv/Scripts/python -m pip install qwen-tts soundfile
   ```
   Set `HF_HOME=<tts>/hf` so the models download into the folder.
2. **Models** (Qwen's Hugging Face account; each includes the 0.68 GB speech tokenizer):
   `Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign` 4.52 GB and `Qwen/Qwen3-TTS-12Hz-1.7B-Base` 4.54 GB. They download on first
   use. Ask first.
3. **Design the voices.** Copy `tools/voice/takes/*.wav` into `<tts>/work/voices/` so the existing takes are kept,
   then:
   ```
   <tts>/venv/Scripts/python -I tools/voice/make_voices.py design --work <tts>/work [--device cuda:0]
   ```
   It makes only the missing takes: `driver_f.1/.2`, `eerie.1/.2`. Send the user the 8 takes and ask which to keep for
   each voice. Copy any new take worth keeping into `tools/voice/takes/`.
4. **Generate the lines**, cloned from the chosen takes:
   ```
   <tts>/venv/Scripts/python -I tools/voice/make_voices.py lines --work <tts>/work --take marta=1 --take driver_m=2 --take driver_f=1 --take eerie=1 [--device cuda:0]
   ```
   It can be resumed: a line already in `<tts>/work/raw/` is skipped, so delete one to redo it.
5. **Finish**: trim, normalise to −1 dBFS, check each clip's length against the expected pace, and copy into
   `Assets/_Project/Audio/Voice/{Marta,DriverMan,DriverWoman,0000}/`:
   ```
   <tts>/venv/Scripts/python -I tools/voice/make_voices.py finish --work <tts>/work --project <repo>
   ```
   Look at every flagged line (too long or short, or clipped) and redo those lines.
6. **The table**, in batch:
   `"<Unity 6000.3.29f1>/Editor/Unity.exe" -batchmode -quit -projectPath <repo> -executeMethod Breaker.EditorTools.VoiceLinesBuilder.Build -logFile <log>`.
   Its log says `[breaker²] Voice table: 99 clips`.
7. **Check and build**: `perl tools/checkbuild/offunity.pl` (expect "0 Error(s)"), then
   `-executeMethod Breaker.EditorTools.CiBuild.Demo` in the background.
8. **Run** `build/Demo/breaker2.exe`. Its `Player.log` should show `[voice] marta.day1.brief.1 clip …s` when the first
   call is answered, and `[voice] driver.flask.full clip …` when the flask is taken in the hut. Keep a screenshot of a
   subtitle with its clip playing in `production/qa/evidence/`.
9. Tick the rows in `design/polish-list.md`, and set the spec's status to built.

## Measured on the first PC (CPU only)

- Intel Core Ultra 7 155U, no NVIDIA GPU: a Voice Design take of 8.5 s took about 2 minutes, about 14× slower than real
  time, with 5.9 GB in use. All 99 lines are about 4½ minutes of speech, so about an hour on such a CPU. A GPU should
  take minutes.
- The Intel NPU (AI Boost) was looked at and not used. Only a third-party OpenVINO port of the 0.6B model runs on it, at
  about the CPU's speed.

## Emotion

The Base (clone) model takes no instruction: a line's mood comes from the chosen take, and from the spoken text's
wording and punctuation (`lines.tsv` may differ from the subtitle in punctuation). Only Voice Design takes an
instruction, but it drifts to a slightly different voice on every line. For the demo's small range (brisk Marta, a
muttering driver), one good take per voice is expected to be enough. If a line comes out flat, adjust its text in
`lines.tsv` and redo it.
