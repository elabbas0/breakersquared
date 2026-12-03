# Quick Design Spec: Story wayfinding

**Type**: Tweak
**System**: Story (day 1) and the job HUD
**GDD Reference**: `design/game-brief.md` (no GDD at `workflow: minimal`); `StoryDirector`, `JobHud`
**Date**: 2026-12-03

## Change Summary

After Marta's first call, players do not know where to go. The objective line shows for 9 seconds and then goes away. The mast is not on the compass because nobody has found it yet. The only directions are "east past the river", said in the middle of a seven-line call. This change keeps the story's next place in front of the player until they get there.

## Motivation

Play report: "it's hard for players to advance after the first phone call, they don't clearly know where to go, it's way too hidden." This was confirmed in play: after the call, the HUD shows the depot's ordinary loads and a compass with nothing on it to the east.

## New Rules

1. **The story names a place at every step.** It always points to one place:

   | Stage | Condition | Place | Line |
   |---|---|---|---|
   | Mast | — | RADIO MAST | `DRIVE UP TO THE RADIO MAST` |
   | Section | In the BANZ | DEPOT | `THE SECTION NEEDS A TRUCK: FORILLA OR GROG AT THE DEPOT` |
   | Section | Not carrying the section | SAWMILL | `LOAD THE BRIDGE SECTION AT THE SAWMILL` |
   | Section | Carrying it | WASHOUT | `BRIDGE SECTION TO THE WASHOUT` |
   | Supply | Not carrying the drums or the box | DEPOT | `LOAD THE DRUMS (TRUCK) AND THE CLINIC BOX (BANZ) AT THE DEPOT` |
   | Supply | Carrying one | VILLAGE | `DRUMS TO THE VILLAGE` / `CLINIC BOX TO THE VILLAGE` |

   The BANZ check applies only before the section is loaded. While standing inside the place's yard, the line says what to do there, not where to go.
2. **A place Marta names counts as found.** When the first call ends, the mast is revealed on the compass without the usual "FOUND" notice. She has said where it is.
3. **The line stays.** The story's line sits under the compass for as long as the stage lasts, followed by the distance and direction: `DRIVE UP TO THE RADIO MAST · 1.5 KM ESE`. For the first 9 seconds of a new line it is in the accent colour. After that it is quieter, but it stays. It is hidden while waiting for the crew, during menus and on the results card.
4. **The compass marks the place.** The story's place has its own mark on the compass strip, in the accent colour and larger than a yard. Like a load's destination, it sits at the edge of the strip when the place is behind the player. When the place is the loaded cargo's destination, the two marks are one.
5. **Marta's loads stand out.** In the yard's list of loads, a story load gets an accent bar and a `FOR MARTA` tag under its name.
6. **A reminder if lost.** If the player has made no progress for 4 minutes (no stage change, and no more than 150 m closer to the place than their closest point so far), Marta texts the line again with the direction from where the player is. She does this at most once per step.

## Tuning Knobs

On `StoryDirector`: `ObjectiveBright` 9 s, `NudgeAfter` 240 s, `NudgeProgress` 150 m.

## Acceptance Criteria

- [ ] After the first call, the compass shows the mast and the line `DRIVE UP TO THE RADIO MAST · x KM E…` still shows a minute later
- [ ] At the mast stage the line changes to the sawmill, and in the BANZ it says a truck is needed
- [ ] At the sawmill, the section offer is marked `FOR MARTA`
- [ ] With the section loaded, the line and the mark point to the washout
- [ ] No regression: ordinary jobs, the delivery bearing and the crew-wait line still work

## GDD Update Required?

No.
