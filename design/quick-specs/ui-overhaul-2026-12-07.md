# Quick Design Spec: The screen UI follows the breaker² UI system

**Type**: Tweak (restyle) + Addition (toasts, save indicator, speaker subtitles, passed-out choice)
**System**: Screen HUD, menus and flow screens (`BreakerHud`, `JobHud`, `PlayerNeeds` vitals, `MenuUi`, `MainMenu`,
`PauseMenu`, `GameIntro`, `DayResults`, `DemoEnding`, `PlayerCondition`, `NoteReader`, `UsePrompt`)
**GDD Reference**: `design/game-brief.md` (no GDD at workflow minimal). The rules: the "breaker² UI system" design
canvas (claude.ai artifact HQzt1zrWTJ77aDNS7RjauY): overview, component inventory, wireframes, HUD priority and the
spec sheet. Numbers below are copied from it at 1920×1080.
**Date**: 2026-12-07

## Change Summary

The screen UI used Unity's default font, a cyan accent on near-black panels and its own sizes and places. It is
redrawn to the UI system's rules: its fonts, colours, plates, type sizes, safe area, screen zones and timings. Four
screen parts the rules name and the game lacked are added. You asked: "overhaul ui using [the canvas] rules", scope
"restyle + missing HUD parts". The phone screen and the three dashboards are not in this change.

## Rules taken from the canvas

1. **Fonts** (`Resources/UiFonts`, OFL / Apache 2.0, licences beside them): Barlow Condensed 500/600/700 for HUD
   words, menus and titles; Barlow 400/500/600 for sentences; IBM Plex Mono 400/500 for numbers that change, caps
   labels and key caps; Special Elite for paper in the world (notes, the day ledger). VT323 is installed for the phone,
   not used yet.
2. **Colours**: plate `#11110D` at 66 % behind every HUD text (no text on the world without one); menus solid
   `#15150F`; text paper `#ECE6D3`; muted `#A49E8C`; amber `#F2A33A` (objective, focus; text on it `#1A1206`); signal
   red `#F0533F` (critical, with a word or shape too); radio blue `#6CB4EE` (Marta, discovery); ok green `#8BCB6B`
   (paid, saved); line `#33332A`; note paper `#E9E2CC` with ink `#2A2620`. High contrast makes plates opaque.
3. **Safe area** 96 px left/right, 54 px top/bottom. Panel: Scale With Screen Size, 1920×1080, match height.
4. **Sizes**: no sentence under 20 px, no caps label under 14 px (at text size 100 %).
5. **Zones** (no two overlap):
   - A compass 560×36 at x 680, y 54; objective line centred, top y 98, 26 px caps, amber distance, 48 characters at most.
   - B job HUD 360 wide at x 1464, y 54: amber 3 px top rule; expanded about 150 px, collapsed to one 40 px line 6 s
     after it last changed, and always on foot.
   - C toasts 360×64 from y 300 down, right edge x 1824, 8 px apart, 3 at most.
   - D focus dot (6 px, 28 px ring when on something) at the centre; use prompt centred, top y 630, 56 px tall:
     key cap 44 px, verb 28 px.
   - E vitals 300×168 at x 96, bottom 54.
   - F subtitles: at most 1100 wide, bottom edge y 984, 32 px, speaker name bold in the speaker's colour.
   - G save indicator bottom right.
   Places with no zone in the canvas: the loads on offer go top left (x 96, y 200); the tyre panel sits above the
   vitals; the clock left of the compass; the key reminder line under the subtitles.
6. **No screen speedometer.** The bottom-right speed / gear / lamp cluster goes: the dashboard shows those. An
   Accessibility setting, *Screen gear readout* (off by default), puts back the gear and the drive mode only.
7. **What hides when**: phone up hides compass, vitals, job HUD and the use prompt; subtitles move left of the phone
   (right edge x 1180). The pause menu hides the HUD; the save indicator stays.
8. **Timing**: HUD parts fade 150 ms in, 250 ms out; toasts 200 ms in, 3.5 s (money 4 s), 300 ms out, sliding 24 px from
   the right; a new objective flashes amber twice (2 × 300 ms); vitals hide 6 s after all are normal; save indicator
   shows at least 1.2 s, then a tick for 0.8 s; menu key repeat 350 / 80 ms. Reduced motion: fades only, no slides.

## The added parts

1. **Toasts** (H7): the news line (`DeliveryGame.Say`) becomes a queue of toasts with a kind: money (paid, charged),
   job (load taken, winch) and found (a yard). A toast has a 16 px mark, a 14 px mono caps label (PAID, CHARGED, JOB,
   FOUND) and a 24 px title. The queue holds 8, shows 3; money goes first, then job, then found; the same toast again
   merges with a count (×2). Phone up: toasts wait.
2. **Save indicator** (F8): every time the game writes its progress (money, runs, yards found, the body, the story) a
   spinning tyre mark and SAVING show bottom right for at least 1.2 s, then a green tick and SAVED for 0.8 s.
3. **Subtitles with a speaker**: a spoken line can name who says it. Marta's lines in radio blue, others amber;
   the player's own mutterings have no name. Accessibility: subtitle size S/M/L/XL (26 / 32 / 40 / 48 px) and
   subtitle background 0–100 %.
4. **Passed out** (F7): after the cut to black the cause shows in red, 56 px (`YOU PASSED OUT · HYPOTHERMIA`, THIRST,
   HUNGER, `HIT BY A VEHICLE`, `UNDER WATER`), with the hour, and two cards 420×300, each saying what it costs:
   - *Wait it out*: what happened before this change: hours pass where you lie, and the cold or the water may finish it.
   - *Wake in the hut*: somebody found you. `HutHours` (6) later, in the hut, fed and warm, `DoctorFee` (120) paid.
   ← → choose, Enter confirms; the mouse works too. Not dying stays possible only by waiting it out. The canvas's third
   card, *Load last save*, is left out: the game keeps no saved position to go back to.

## Menus and flow screens

- **Main menu**: BREAKER with an amber ², 168 px, at x 96, y 150, its line under it; items 40 px Barlow Condensed 600
  on a 64 px pitch from y 400; the selected item amber with a 6 px amber bar on its left; a map's saved progress in
  16 px mono under its item; key hints bottom left as key caps; build bottom right.
- **Settings**: tabs GRAPHICS · AUDIO · CONTROLS · ACCESSIBILITY · GAME (Q / E, or the shoulder buttons); rows 56 px:
  label left 26 px, `‹ value ›` right in mono; the selected row amber-outlined; a help panel on the right says what the
  selected setting does.
- **Pause**: PAUSED 72 px, the menu on the left, a status panel on the right (time, money, load, vehicle, last save);
  online, an amber `THE GAME GOES ON` banner at the top. Main menu asks first.
- **Loading**: the map's name 64 px at x 96, a 4 px bar across the safe width at the bottom, `LOADING · 64 %`. No tips:
  the game explains nothing outside the notes in the world.
- **Intro**: as now, in the new type.
- **Day results**: a paper ledger card 900 wide, Special Elite, the day's title 64 px, three 64 px stars each with
  the goal it stands for, ledger lines with a dashed rule, lines appearing 0.3 s apart (any key shows them all), the
  continue key at the bottom.
- **End of demo**: left, END OF DEMO / THANKS FOR DRIVING. 112 px and the day's figures; right, the credits roll in a
  744 px column, role 22 px muted, names 32 px; hold Space (or A) to roll 4× faster.
- **Notes** in the world: Special Elite on note paper.

## Tuning Knobs

| Knob | Where | Default | Why |
|---|---|---|---|
| Colours, plate alpha, fonts | `UiTheme` | as above | The look in one place |
| Toast hold / money hold | `Toasts` | 3.5 s / 4 s | How long news stays |
| Job HUD collapse | `JobHud.CollapseAfter` | 6 s | How long the full job panel stays after a change |
| Vitals auto-hide | `PlayerNeeds.VitalsHideAfter` | 6 s | |
| `HutHours`, `DoctorFee` | `PlayerCondition` | 6 h, 120 | The price of being found |
| Subtitle size, background | Settings › Accessibility | M, 66 % | |
| Screen gear readout | Settings › Accessibility | off | |

## Acceptance Criteria

- [ ] Every screen text is in the new fonts and colours, on a plate where it lies over the world.
- [ ] HUD parts sit in their zones at 1920×1080 and at a 4:3 and a 21:9 window, and none overlap.
- [ ] No speed on screen while driving; the gear readout appears only with the setting on.
- [ ] Two deliveries and a found yard in a row make three toasts, newest under the oldest, each going after its time.
- [ ] SAVING shows when money changes, then SAVED.
- [ ] Marta's call lines show `MARTA:` in blue.
- [ ] Passing out shows the cause and two cards; *Wake in the hut* puts you in the hut 6 h later, 120 poorer.
- [ ] Main menu, settings (each tab), pause, loading, day results and the ending match their boards.
- [ ] Keyboard, mouse and gamepad each work every menu and the passed-out cards.

## Not in this change

The phone screen (VT323), the dashboards, the colour-blind marker setting, hold-or-toggle per action, changed-setting
dots, the notification ping, photo mode, static font atlases (the fonts are dynamic for now), localisation tables
for the new words (they go through `UiStrings` / `MenuUi.T` keys with English fallbacks, as the menus do now).

## Decisions made while building (2026-12-07)

- **Panel scale** matches height (`BreakerPanel.asset` `m_Match: 1`), as the canvas asks. Below 1620 reference px of
  width (a 4:3 window) the job panel moves under the objective line (top 150) and the toasts start at y 420, so
  nothing in the top right runs into the compass (`JobHud.NarrowWidth`).
- **Settings tabs** hold: GRAPHICS (quality, render scale, full screen, vsync, field of view) · AUDIO (master volume)
  · CONTROLS (mouse sensitivity, KEYS → the rebinding pages) · ACCESSIBILITY (text size, high contrast, reduced
  motion, subtitle size, subtitle background, gear on screen) · GAME (hunger/thirst/cold, consequences, strange
  things). Every change still takes effect and is saved at once, so there are no DEFAULTS / APPLY buttons.
- **Day card** stars are painted (no face has a star glyph); the goals are *the village has its bridge*, *no more
  than one recovery*, *no recovery, inside 11 hours*, the same rules the stars were already given by. The dashed
  rule is a fine solid rule: UI Toolkit draws no dashed borders.
- **Ending**: the credits' opening block (up to the second `## ` title) is said on the left under the thanks; the
  rest rolls on the right. Figures: money, loads delivered, drivers lost.
- **Vitals** show the share left for food and water, not time left: nothing tracks how fast they fall.
- **Screenshot run**: `breaker2.exe -uishots <folder>` (`UiShots`) walks every screen and writes a PNG of each.
