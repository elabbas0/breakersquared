# Quick Design Spec: Spoken voice lines for the demo

**Type**: Addition (audio, content)
**System**: Subtitles (`Subtitle`, `SubtitleView`) · the phone (`Phone`, `DialogueLines`, `PhoneVoice`) · Day 1 story
**GDD Reference**: `design/game-brief.md`; `design/quick-specs/playtest-fixes-2026-12-06.md` (the phone's babble voice);
`design/quick-specs/ui-overhaul-2026-12-07.md` (H6/P8, speaker subtitles)
**Date**: 2026-12-07
**Status**: APPROVED 2026-12-07: the line list as written (with both ✱ changes), the voices, two driver voices, and generation on the CPU with Qwen's official package and the 1.7B models. Game side built (compiles); clips not yet made: see `tools/voice/HANDOVER.md`.

## Change Summary

Everything anyone says in the demo is text only today. The driver's own remarks are subtitles in silence. Marta and the
voice on the phone are subtitles over made-up syllables (`PhoneVoice.Babble`, "until real voices are recorded"). This
change records real voices with Qwen3-TTS, an open text-to-speech model (Apache-2.0). Each line that has a clip plays
it with its subtitle. A line with no clip shows its subtitle as now: the phone still babbles, and the driver stays
silent.

## Speakers and voices

Each voice is designed once from a description with `Qwen3-TTS-12Hz-1.7B-VoiceDesign`. The chosen take becomes that
speaker's reference clip, and every line is then cloned from it with `Qwen3-TTS-12Hz-1.7B-Base`. Voice Design on its
own makes a slightly different voice on every call, so design-then-clone keeps one speaker sounding the same across
all their lines.

| Speaker | Subtitle tag | Heard | Voice description (the Voice Design prompt) |
|---|---|---|---|
| **Marta**, the dispatcher | `MARTA` (radio blue) | in the phone's earpiece: band-passed in game | Woman in her early fifties, a road dispatcher in a cold northern lake country. Low, slightly husky alto. Brisk and dry, tired after a long night, steady and warm underneath. Plain English with a faint Nordic lilt. Talks quickly, like someone with three other calls waiting. |
| **The driver, man** (the player) | none (the player's own voice) | close, dry, unfiltered | Man in his forties, a truck driver. Mid-low baritone, a little hoarse from the cold. Mutters to himself, matter-of-fact, dry humour, unhurried. Plain English, faint northern European accent. |
| **The driver, woman** (the player) | none | close, dry, unfiltered | Woman in her forties, a truck driver. Low, slightly rough voice, a little hoarse from the cold. Mutters to herself, matter-of-fact, dry humour, unhurried. Plain English, faint northern European accent. |
| **0000**, whatever that is | `0000` (amber) | in the earpiece, band-passed, a little quieter | Old voice of uncertain age, very slow, flat and quiet, close to a whisper. No emotion, as if reading names off a list from far away. |

The driver has two voices, a man and a woman, recorded line for line. Each player picks one: setting `settings.driver_voice`
(0 man, the default; 1 woman), stored on that machine and used only for that player's own lines.

## Which lines get voiced

99 clips: Marta 19, the driver 39 × 2 voices, 0000 2. The key is also the clip's file name. ✱ = the subtitle text changes so it
matches what is spoken (see notes).

### Marta: calls (`DialogueLines`, `Phone.cs`)

| Key | Line |
|---|---|
| `marta.day1.brief.1` | Still on your tea? Finish it. I've got a job and it won't wait. |
| `marta.day1.brief.2` | Storm took the long bridge out last night. The village has been on generators for two days. |
| `marta.day1.brief.3` | Diesel's nearly gone, and the clinic needs its supplies. |
| `marta.day1.brief.4` | Take the BANZ up to the old radio mast, east past the river. It's on your compass. From up there you'll see what's left of the bridge and which tracks are still standing. |
| `marta.day1.brief.5` | Stake the ones that'll hold a truck. Then the bridge section comes from the sawmill to the washout, and the drums go over. |
| `marta.day1.brief.6` | Low range and the diff lock where it's soup. Let some air out of the tyres if you're sinking. |
| `marta.day1.brief.7` | Get it there before dark. Signal's rubbish down by the river, so get up high if you need me. I'll text you the list. |
| `marta.day1.mast.1` | You're at the mast? Good. Then you've seen it for yourself. |
| `marta.day1.mast.2` | The section is on the deck at the sawmill. Mind the soft ground on the way back. |
| `marta.day1.bridge.1` | They tell me the bridge is holding. Well done. |
| `marta.day1.bridge.2` | Drums and the clinic box are waiting at the depot. Straight over to the village with them. |
| `marta.day1.end.1` | That's the lot. The village has its diesel and the clinic has its box. |
| `marta.day1.end.2` | Go and get warm. There's tea. Tomorrow it's the power line. |
| `marta.dial.open` | What is it? I'm up to my neck here. |
| `marta.dial.next.0` ✱ | It's on your list: up to the mast, to see the way. That's next. |
| `marta.dial.next.1` ✱ | It's on your list: the bridge section to the washout. That's next. |
| `marta.dial.next.2` ✱ | It's on your list: the drums and the box to the village. That's next. |
| `marta.dial.stakes` | Follow the stakes where there are any. And mind the soft ground. |
| `marta.dial.done` | Nothing left for you today. Go and get warm. |

### 0000: the night call (`anomaly.names`)

| Key | Line |
|---|---|
| `0000.names.1` | … (no clip: silence, the subtitle alone, as now) |
| `0000.names.2` | Halvorsen. Lindqvist. Aro. Petrov. Halvorsen. Niemi. |
| `0000.names.3` | …and you. |

### The driver (`KeyBoard`, `PlayerRig`, `PlayerNeeds`, `StoryDirector`, `HaulerDriverInput`)

| Key | Line |
|---|---|
| `driver.keys.scout` | The scout car. I find the way, then. |
| `driver.keys.forilla` | FORILLA. Right. |
| `driver.keys.grog` | GROG. Right. |
| `driver.keys.none` | No keys. They are on the board in the hut. |
| `driver.keys.not_mine` | Not my keys. |
| `driver.flask.full` | Flask's full. Six cups. |
| `driver.sandwiches.take` | Sandwiches. Two. |
| `driver.tea.better` | That's better. |
| `driver.stew.good` | Hot stew. Good. |
| `driver.tea.left.1` … `.5` | Tea. 1 (… 5) left in the flask. (5 clips, the number spoken) |
| `driver.tea.last` | That's the last of the tea. |
| `driver.flask.none` | No flask. There's one in the hut. |
| `driver.flask.empty` | Flask's empty. |
| `driver.sandwich.eat` | Sandwich. |
| `driver.food.none` | Nothing to eat on me. |
| `driver.thirst` | Mouth's like sandpaper. |
| `driver.hunger` | I could eat a horse. |
| `driver.cold` | Can't feel my fingers. |
| `driver.stake.out` | Out of stakes. |
| `driver.stake.left.1` … `.11` | Stake in. 1 (… 11) left. (11 clips) |
| `driver.stake.left.0` ✱ | Stake in. That was the last one. |
| `driver.held.1` | Not going anywhere without the others. |
| `driver.held.2` | I can't go alone. Wait for the crew. |
| `driver.held.3` | Better let the others get here first. |
| `driver.held.4` | Not yet. We go together. |

### Not voiced

- **CALL LOST**: a notice from the phone, not speech.
- **The texts** (`day1.list`, `help.*` …): written on the phone's screen.
- **The objective lines, the HUD, the menus**: UI, not speech.
- **`UiShots`'s Marta line**: development screenshots only.
- **BANZ. Right.**: never said. Taking the BANZ's keys always gives the scout line (`CrewKeys.IsScout`).

### Notes on the ✱ lines

- **Marta's "what's next"** reads the note off the phone today, lower-cased ("mast: see the way"), which can't be
  spoken naturally. Each of the three notes gets its own spoken line, chosen by the note's index, and the subtitle
  shows the same words.
- **"Stake in. 0 left."** becomes "Stake in. That was the last one."

## Files

- **Masters** (outside the repo): the Qwen3-TTS work folder (below), `out/<key>.wav`, 24 kHz mono as the model writes
  it, kept so a line can be redone. The voice reference takes are in `voices/<speaker>.wav`.
- **In the project**: `Assets/_Project/Audio/Voice/<Folder>/<key>.wav` (`Marta/`, `DriverMan/`, `DriverWoman/`, `0000/`; the woman's files are `<key>.f.wav`, the man's plain `<key>.wav`). Each clip is
  trimmed to 60 ms of silence at either end, its peak normalised to −1 dBFS, 16-bit mono. Unity compresses them on
  import (Vorbis, quality 0.5, mono, Decompress On Load), so the repo holds WAV and the build holds OGG. There is no
  converter on this machine and none is needed.
- **The table**: `Assets/_Project/Resources/Voice/VoiceLines.asset`, a `VoiceLines` ScriptableObject that lists key →
  clip, with a gain per speaker and the phone's band (high-pass and low-pass cut-offs). The batch method
  `Breaker.EditorTools.VoiceLinesBuilder.Build` fills it from the folder (key = file name) and sets the import settings.
  Running it again picks up new or redone clips. No key or clip is written in code.

## How a clip plays with its subtitle

1. **Every spoken line has a key.** `Subtitle.Say(key, english, seconds, speaker)`: the text is `MenuUi.T(key)` when a
   translation exists, otherwise the English given at the call. This is the same pattern the UI uses, so the lines are
   ready for localisation. `SayOneOf` takes the pairs (key, English).
2. **The driver's own lines** look up `<key>.f` first when the player chose the woman's voice, then `<key>`. They play on one 2D voice source (`VoiceOver`, made on first use, unfiltered). A new line stops
   the one before, just as a new subtitle replaces the old. The subtitle stays for at least the clip's length + 0.3 s.
3. **Phone lines** (`DialogueLines.Line` gets its key): if the line has a clip, `Phone.Speak` plays it on the phone's
   voice source, through its high-pass and low-pass filters (300 Hz / 3.4 kHz, from the table), and waits the clip's
   length plus a 0.25 s gap. If it has none, it babbles for the time worked out from the text, as now. A call lost
   mid-line stops the clip.
4. **Volume**: the voice sources follow the master volume, as every sound does. A voice slider is a polish row.
5. **The log**: each line writes `[voice] <key> clip 2.41s` or `[voice] <key> no clip`, so a build's log shows which
   lines spoke.

## The tool: Qwen3-TTS

- **Licence**: Apache-2.0 (© 2026 Alibaba Cloud). The pages place no limit on the audio it makes or on commercial use.
  The game ships only the audio, not the model.
- **Needs**: Python 3.12 (as the README suggests), `pip install qwen-tts`, PyTorch. The README is written for an NVIDIA
  GPU (`cuda:0`, optional FlashAttention 2). It states no VRAM figure, does not mention Windows, and does not say
  whether a CPU works.
- **This machine**: Intel Core Ultra 7 155U, Intel graphics (no NVIDIA, so no CUDA), 15.5 GB RAM, 395 GB free on C:.
  No Python. Running on the CPU in float32 should fit in memory with one model loaded at a time; the speed is unknown
  until tried.
- **Weights** (Hugging Face, measured): VoiceDesign 1.7B 4.52 GB, Base 1.7B 4.54 GB, CustomVoice 1.7B 4.52 GB,
  Base 0.6B 2.52 GB. Each includes the 0.68 GB speech tokenizer.
- **Work folder**: `C:\Users\Absheron\tools\qwen3-tts\`, outside the repo: its own Python, a venv, the model cache,
  the scripts and the masters.

## Acceptance Criteria

- [ ] All 99 clips are in `Assets/_Project/Audio/Voice/`. Each is within 0.5 s of its expected length at the speaker's
      pace, has a peak between −3 and −0.5 dBFS, and is not clipped.
- [ ] Every line in the tables plays its clip with its subtitle. A line whose clip is removed still shows its subtitle
      (the phone babbles, the driver is silent).
- [ ] `perl tools/checkbuild/offunity.pl` reports 0 errors. `CiBuild.Demo` builds.
- [ ] The built demo's log shows `[voice] marta.day1.brief.1 clip …` after the first call is answered, and a driver
      line after the flask is taken.

## Decisions (2026-12-07)

1. Line list approved as written, both ✱ changes included.
2. Voices approved; the driver gets both a man's and a woman's voice.
3. Generation on this laptop's CPU with Qwen's official `qwen-tts` and the 1.7B Voice Design and Base models. The NPU was
   looked at: only a third-party OpenVINO port of the 0.6B model runs on it, at about the CPU's speed.
